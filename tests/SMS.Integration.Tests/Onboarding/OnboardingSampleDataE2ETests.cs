using System.Diagnostics;
using System.Net;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;
using Xunit.Abstractions;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — sample (demo) data, D-27: provenance in onboarding.DemoRecords instead of IsDemo columns, created through each
/// module's own service paths, cleaned in reverse order, a demo record that real data uses is kept and reported.
/// TS-50-018/019, BR-50-009/010, row 352 (load &lt; 15 s).
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingSampleDataE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingSampleDataE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;
    private readonly ITestOutputHelper _out;

    public OnboardingSampleDataE2ETests(SapWebApplicationFactory factory, ITestOutputHelper output)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50D");
        _out = output;
    }

    private const string DemoPartners =
        "SELECT p.UUID, p.SupplierName, p.IsCustomer, p.IsVendor FROM suppliers.BusinessPartners p " +
        "JOIN onboarding.DemoRecords d ON d.OrganizationId = p.OrganizationId AND d.EntityRef = CONVERT(nvarchar(100), p.UUID) " +
        "WHERE p.OrganizationId = @o";

    private const string DemoProducts =
        "SELECT COUNT(*) FROM inventory.Products p JOIN onboarding.DemoRecords d ON d.OrganizationId = p.OrganizationId " +
        "AND (d.EntityRef = CONVERT(nvarchar(100), p.Uuid) OR d.EntityRef = CONVERT(nvarchar(100), p.Id)) " +
        "WHERE p.OrganizationId = @o AND d.EntityType = 'Product'";

    // ── TS-50-018 / BR-50-009 / row 352 ──────────────────────────────────────────

    [Fact]
    public async Task Load_creates_the_planned_records_all_tagged_and_under_15s()
    {
        var o = await _root.NewOrgAsync("DEM");
        var k = o.K;
        var plan = await k.Ok(k.Get(Ob.SampleData), "sample data plan");
        plan.B("hasDemo").Should().BeFalse(J.Short(plan));

        var sw = Stopwatch.StartNew();
        await k.Ok(k.Post($"{Ob.SampleData}/load"), "load sample data");
        sw.Stop();
        _out.WriteLine($"PERF row 352: demo data load = {sw.Elapsed.TotalSeconds:0.0} s");

        var partners = await _f.QueryAsync(DemoPartners, ("@o", o.OrgId));
        partners.Count(p => (bool)p["IsCustomer"]!).Should().Be(5, "5 demo customers (TS-50-018)");
        partners.Count(p => (bool)p["IsVendor"]! && !(bool)p["IsCustomer"]!).Should().Be(3, "3 demo vendors");
        partners.Should().OnlyContain(p => ((string)p["SupplierName"]!).EndsWith("(Demo)"), "D-27: demo names never collide with real ones");
        (await _f.CountAsync(DemoProducts, ("@o", o.OrgId))).Should().Be(20, "20 demo products");

        var refs = await k.Ok(k.Get("/api/onboarding/demo/refs?entityType=Customer"), "demo refs");
        J.Short(refs).Should().Contain(partners.First(p => (bool)p["IsCustomer"]!)["UUID"]!.ToString()!, "the Demo badge reads these");
        (await k.Ok(k.Get(Ob.SampleData), "plan")).B("hasDemo").Should().BeTrue();

        (await k.Post($"{Ob.SampleData}/load")).Status.Should().BeOneOf([HttpStatusCode.Conflict, HttpStatusCode.BadRequest], "a second load is refused (D-27)");
        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15), "row 352");
    }

    // ── TS-50-019 / BR-50-010 ────────────────────────────────────────────────────

    [Fact]
    public async Task Cleanup_removes_demo_records_keeps_real_data_and_keeps_used_demo_records()
    {
        var o = await _root.NewOrgAsync("CLN");
        var k = o.K;
        var realCustomer = await k.CreateCustomerAsync("Real customer");
        await k.Ok(k.Post($"{Ob.SampleData}/load"), "load sample data");

        // A real document now uses one demo customer.
        var demoCustomer = (Guid)(await _f.QueryAsync(DemoPartners + " AND p.IsCustomer = 1", ("@o", o.OrgId))).First()["UUID"]!;
        var realProduct = await k.CreateProductAsync("Real product", 10m, 20m);
        await k.CreateSaleOrderAsync(new Partner(demoCustomer, "demo"), o.Pkr, SapKit.Line(realProduct, 1m));

        var result = await k.Ok(k.Delete(Ob.SampleData), "clean up sample data");
        J.Short(result).Should().Contain(demoCustomer.ToString(), "the kept demo record is reported (D-27)");

        var left = await _f.QueryAsync(DemoPartners, ("@o", o.OrgId));
        left.Select(p => (Guid)p["UUID"]!).Should().Equal([demoCustomer], "only the used demo customer is kept");
        (await _f.CountAsync(DemoProducts, ("@o", o.OrgId))).Should().Be(0, "demo products are gone");
        (await _f.CountAsync("SELECT COUNT(*) FROM suppliers.BusinessPartners WHERE UUID = @u", ("@u", realCustomer.Uuid))).Should().Be(1, "real data untouched");
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.Products WHERE Uuid = @u", ("@u", realProduct.ProductUuid))).Should().Be(1);
        (await _f.CountAsync("SELECT COUNT(*) FROM demand.sale_orders WHERE OrganizationId = @o", ("@o", o.OrgId))).Should().Be(1, "only the real sale order is left");
    }

    [Fact]
    public async Task Sample_data_needs_SAMPLE_DATA_MANAGE()
    {
        var o = await _root.NewOrgAsync("DPR");
        var clerk = await SalesPreOrder.PreOrder.LoginWithPermissionsAsync(o.K, "clerk", "INVENTORY_VIEW");
        (await o.K.Post($"{Ob.SampleData}/load", null, clerk)).ShouldBeForbidden("load");
        (await o.K.Delete(Ob.SampleData, clerk)).ShouldBeForbidden("cleanup");
        (await o.K.Get("/api/onboarding/demo/refs?entityType=Customer", clerk)).Status.Should().Be(HttpStatusCode.OK, "refs: any signed-in user");
    }
}
