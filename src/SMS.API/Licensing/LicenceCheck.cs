using SMS.Shared.Licensing;
using SMS.Shared.Pagination;

namespace SMS.API.Licensing;

/// <summary>
/// The licence check of the pharmacy package (deploy/pharmacy). It exists only in a build made with
/// -p:LicencePublicKeyFile=..., which puts our public key inside the program: no setting or file on the computer turns it off.
/// </summary>
public static class LicenceCheck
{
    private const string KeyResource = "licence-public-key";

    public sealed record ActivateRequest(string? Licence);

    private static string? PublicKey()
    {
        using var s = typeof(LicenceCheck).Assembly.GetManifestResourceStream(KeyResource);
        if (s is null) return null;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>Call after the database is ready and before the endpoints are mapped.</summary>
    public static void UseLicenceCheck(this WebApplication app)
    {
        if (PublicKey() is not { } publicKey) return;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The licensed SMS package runs on Windows only.");

        var store = new LicenceStore(app.Configuration["Data:mainOrg"]!);
        var gate = new LicenceGate(store, publicKey, ThisComputer.Read());

        app.Use(async (context, next) =>
        {
            if (Refusal(gate, context.Request) is not { } refused) { await next(context); return; }
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { success = false, message = refused.Message, code = "LICENCE_" + refused.State.ToString().ToUpperInvariant() });
        });

        app.MapGet("/api/licence/status", () => Results.Ok(ApiResponse<object>.Ok(Describe(gate.Current())))).AllowAnonymous();
        app.MapPost("/api/licence/activate", (ActivateRequest request) => gate.Activate(request.Licence) is { } problem
            ? Results.BadRequest(ApiResponse.Fail(problem))
            : Results.Ok(ApiResponse<object>.Ok(Describe(gate.Current()), "The licence is active."))).AllowAnonymous();
    }

    private static object Describe(LicenceStatus s) => new
    {
        state = s.State.ToString(), s.Message, s.ComputerCode, s.Pharmacy, expires = s.Expires?.ToString("yyyy-MM-dd"), s.DaysLeft,
        warn = s.State == LicenceState.Grace || (s.State == LicenceState.Active && s.DaysLeft <= LicenceGate.WarnDays)
    };

    private static LicenceStatus? Refusal(LicenceGate gate, HttpRequest request)
    {
        var path = request.Path;
        if (!path.StartsWithSegments("/api") && !path.StartsWithSegments("/hubs")) return null; // the screens themselves
        // Signing in, and what Install-SMS.ps1 needs before the pharmacy has its licence. Neither sells nor shows anything.
        if (path.StartsWithSegments("/api/licence") || path.StartsWithSegments("/api/auth") || path.StartsWithSegments("/api/system/organizations")) return null;

        var status = gate.Current();
        if (status.CanWrite) return null;
        return status.CanRead && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) ? null : status;
    }
}
