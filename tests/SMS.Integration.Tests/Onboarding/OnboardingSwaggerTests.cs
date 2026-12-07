using FluentAssertions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 task 357 — the OpenAPI document is generated at runtime from the real host; every Onboarding action (and the A50 document
/// PDF / email routes in Finance and Demand) must be in it, and no two Onboarding actions may share a route.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingSwaggerTests</c>.</para>
/// </summary>
public sealed class OnboardingSwaggerTests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapWebApplicationFactory _f;

    public OnboardingSwaggerTests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
    }

    [Fact]
    public void Every_onboarding_action_is_in_the_swagger_document()
    {
        var doc = _f.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        var rows = _f.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
            .SelectMany(g => g.Items)
            .Select(a => (Method: a.HttpMethod ?? "", Path: "/" + (a.RelativePath ?? "").Split('?')[0],
                Assembly: ((ControllerActionDescriptor)a.ActionDescriptor).ControllerTypeInfo.Assembly.GetName().Name))
            .ToList();

        var onboarding = rows.Where(r => r.Assembly == "SMS.Modules.Onboarding").ToList();
        onboarding.Should().NotBeEmpty();
        onboarding.GroupBy(r => (r.Method, P: Normalize(r.Path))).Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty("no route hides another");

        var missing = onboarding.Where(r => Find(doc, r.Method, r.Path) is null).Select(r => $"{r.Method} {r.Path}").ToList();
        missing.Should().BeEmpty();

        foreach (var (method, path) in new[]
                 {
                     ("GET", "/api/onboarding/setup/status"), ("POST", "/api/onboarding/setup/apply"), ("GET", "/api/system/setup-defaults"),
                     ("GET", "/api/onboarding/checklist"), ("POST", "/api/onboarding/sample-data/load"),
                     ("GET", "/api/onboarding/document-templates"), ("GET", "/api/onboarding/email-templates"),
                     ("GET", "/api/sale-quotations/{uuid}/pdf"), ("GET", "/api/customer-payments/{uuid}/pdf"),
                     ("POST", "/api/sales-invoices/{uuid}/email"), ("POST", "/api/sale-quotations/{uuid}/email"), ("POST", "/api/purchase-orders/{uuid}/email")
                 })
            Find(doc, method, path).Should().NotBeNull($"{method} {path} is documented");
    }

    private static OpenApiOperation? Find(OpenApiDocument doc, string method, string path)
    {
        var key = StripConstraints(path);
        var item = doc.Paths.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
        return item?.Operations.FirstOrDefault(o => o.Key.ToString().Equals(method, StringComparison.OrdinalIgnoreCase)).Value;
    }

    private static string StripConstraints(string path) => System.Text.RegularExpressions.Regex.Replace(path, @"\{(\w+):[^}]+\}", "{$1}");
    private static string Normalize(string path) => System.Text.RegularExpressions.Regex.Replace(StripConstraints(path), @"\{\w+\}", "{}").ToLowerInvariant();
}
