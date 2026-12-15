using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace SMS.Integration.Tests;

/// <summary>
/// The Warehouse "receiving check": GRN submit refuses (422) until every line has a PASS / FAIL / PARTIAL recorded.
/// The older host tests (MIV, procurement-to-issue, manufacturing, vendor compatibility) were written before that
/// rule and stopped at GRN submit. This records PASS on each line the way <c>SapKit.ReceiveAllAsync</c> does: the
/// line PATCH rewrites the whole line, so everything it holds is sent back unchanged.
/// </summary>
internal static class GrnReceivingCheck
{
    /// <summary>
    /// A submitted receipt whose lines need inspection waits in PENDING_QC; confirming QC is what submits its approval, and
    /// approving it before that is refused. This saves a Pass for each line still to inspect, then confirms QC. A receipt that
    /// is not in QC is left alone.
    /// </summary>
    public static async Task ConfirmQcIfPendingAsync(HttpClient client, Guid grnUuid)
    {
        var read = await client.GetAsync($"/api/grns/{grnUuid}");
        var raw = await read.Content.ReadAsStringAsync();
        read.StatusCode.Should().Be(HttpStatusCode.OK, $"read GRN — {raw}");
        var grn = JsonDocument.Parse(raw).RootElement.GetProperty("result");
        if (grn.GetProperty("status").GetString() != "PENDING_QC") return;

        foreach (var line in grn.GetProperty("lines").EnumerateArray())
        {
            var needs = line.GetProperty("requiresInspection").GetBoolean();
            var done = line.TryGetProperty("inspectionResult", out var r) && r.ValueKind == JsonValueKind.String;
            if (!needs || done) continue;

            var inspect = await client.PostAsJsonAsync(
                $"/api/grns/{grnUuid}/lines/{line.GetProperty("uuid").GetGuid()}/inspect",
                new { InspectionResult = "Pass", QtyAccepted = line.GetProperty("qtyReceived").GetDecimal(), QtyRejected = 0m });
            inspect.StatusCode.Should().Be(HttpStatusCode.OK, $"save the inspection — {await inspect.Content.ReadAsStringAsync()}");
        }

        var confirm = await client.PostAsJsonAsync($"/api/grns/{grnUuid}/qc-confirm", new { QcNotes = (string?)null });
        confirm.StatusCode.Should().Be(HttpStatusCode.OK, $"GRN QC confirm — {await confirm.Content.ReadAsStringAsync()}");
    }

    public static async Task PassAllAsync(HttpClient client, Guid grnUuid)
    {
        var read = await client.GetAsync($"/api/grns/{grnUuid}");
        var raw = await read.Content.ReadAsStringAsync();
        read.StatusCode.Should().Be(HttpStatusCode.OK, $"read GRN — {raw}");
        var grn = JsonDocument.Parse(raw).RootElement.GetProperty("result");

        foreach (var line in grn.GetProperty("lines").EnumerateArray())
        {
            JsonElement P(string name) => line.EnumerateObject().First(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
            object? Val(string name)
            {
                var v = P(name);
                return v.ValueKind switch
                {
                    JsonValueKind.Null   => null,
                    JsonValueKind.Number => v.GetDecimal(),
                    JsonValueKind.String => v.GetString(),
                    _                    => v.GetRawText()
                };
            }

            var patch = await client.PatchAsJsonAsync($"/api/grns/{grnUuid}/lines/{P("uuid").GetGuid()}", new
            {
                VariantUuid     = Val("variantUuid") is string s ? Guid.Parse(s) : (Guid?)null,
                QtyReceived     = P("qtyReceived").GetDecimal(),
                QtyAccepted     = P("qtyAccepted").GetDecimal(),
                QtyRejected     = P("qtyRejected").GetDecimal(),
                RejectionReason = Val("rejectionReason"),
                BinUuid         = Val("binUuid") is string b ? Guid.Parse(b) : (Guid?)null,
                BatchNumber     = Val("batchNumber"),
                ExpiryDate      = Val("expiryDate") is string e ? DateTime.Parse(e, System.Globalization.CultureInfo.InvariantCulture) : (DateTime?)null,
                UnitCost        = Val("unitCost") as decimal?,
                QcResult        = "PASS"
            });
            patch.StatusCode.Should().Be(HttpStatusCode.OK, $"record the receiving check — {await patch.Content.ReadAsStringAsync()}");
        }
    }
}
