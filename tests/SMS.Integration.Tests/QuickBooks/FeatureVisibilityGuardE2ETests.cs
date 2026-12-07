using System.Net;
using FluentAssertions;
using SMS.Integration.Tests.RouteClassification;
using SMS.Integration.Tests.SalesPreOrder;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.QuickBooks;

/// <summary>
/// A51 P4 on the real host (LocalDB): the feature guard (Status / IsVisible / grandfather / licence) in front of the QuickBooks
/// endpoints, and the per-feature list on GET api/tenant/current. Every status change is undone in a finally block.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~FeatureVisibilityGuardE2ETests</c>.</para>
/// </summary>
public sealed class FeatureVisibilityGuardE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Feature    = "MODULE_INTEGRATION";
    private const string Connection = "/api/integrations/quickbooks/connection";

    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;

    public FeatureVisibilityGuardE2ETests(SapWebApplicationFactory factory)
    {
        _f    = factory;
        _root = new SapKit(factory, "FVG");
    }

    private async Task<JsonElementState> StateAsync(SapKit org)
    {
        var current = await org.Ok(org.Get("/api/tenant/current"), "tenant/current");
        var state = current.A("featureStates").Single(s => s.S("code") == Feature);
        var enabled = current.A("enabledFeatureCodes").Select(e => e.GetString()).ToList();
        return new JsonElementState(state.S("status")!, state.B("isVisible"), state.B("usable"), state.B("includedInPlan"), enabled.Contains(Feature));
    }

    private sealed record JsonElementState(string Status, bool IsVisible, bool Usable, bool IncludedInPlan, bool Listed);

    [Fact]
    public async Task QuickBooks_endpoints_are_refused_when_the_organization_does_not_hold_the_QuickBooks_feature()
    {
        var (_, enterprise, _) = await _root.SecondOrganizationAsync("FVGE");
        (await enterprise.Get(Connection)).Status.Should().Be(HttpStatusCode.OK, "ENTERPRISE includes MODULE_INTEGRATION");

        // BASIC does not include QuickBooks (TenancyFeatureCatalog.BasicExclusions).
        var email = $"fvgb-{Guid.NewGuid():N}@a51-qa.test";
        var created = await _root.Ok(_root.Post("/api/system/organizations", new
        {
            OrgCode = $"X{Guid.NewGuid():N}"[..10].ToUpperInvariant(), OrgName = $"{_root.Marker} Basic {Guid.NewGuid():N}"[..30],
            Plan = "BASIC", AdminFirstName = "Basic", AdminLastName = "Admin", AdminEmail = email
        }), "create a BASIC organization");
        var orgId = created.G("organizationId");
        await _f.SetPasswordAsync(email, "Org2@12345!");
        await _f.ExecuteAsync("UPDATE auth.UserAccounts SET IsActive = 1 WHERE Email = @e", ("@e", email));
        var org = new SapKit(_f, "FVGP", _f.CreateBearerClient(await _f.LoginAsync(email, "Org2@12345!")));

        var refused = await org.Get(Connection);
        refused.Status.Should().Be(HttpStatusCode.Forbidden, "the plan does not include QuickBooks");
        refused.Raw.Should().Contain("MODULE_NOT_LICENSED");
        (await org.Post("/api/integrations/quickbooks/connect")).Status.Should().Be(HttpStatusCode.Forbidden);

        var before = await StateAsync(org);
        before.IncludedInPlan.Should().BeFalse("the menu hides QuickBooks for this organization");
        before.Usable.Should().BeFalse();

        // The super admin licenses it by hand: the organization's own licence wins over the plan.
        await _root.SetFeatureAsync(orgId, Feature, true);
        (await org.Get(Connection)).Status.Should().Be(HttpStatusCode.OK);
        var after = await StateAsync(org);
        after.Usable.Should().BeTrue();
        after.IncludedInPlan.Should().BeTrue();
    }

    [Fact]
    public async Task ComingSoon_and_hidden_features_are_403_and_reported_per_feature_unless_the_organization_is_grandfathered()
    {
        var (grandfatheredId, grandfathered, _) = await _root.SecondOrganizationAsync("FVGG");
        var (_, plain, _) = await _root.SecondOrganizationAsync("FVGN");

        // Live: usable, visible, in plan; enabledFeatureCodes keeps its meaning.
        var live = await StateAsync(plain);
        live.Should().Be(new JsonElementState("Live", true, true, true, true));

        await _f.ExecuteAsync(
            "UPDATE tenant.OrganizationFeatures SET IsGrandfathered = 1 WHERE OrganizationId = @o " +
            "AND FeatureDefinitionId = (SELECT Id FROM tenant.FeatureDefinitions WHERE FeatureCode = @c)",
            ("@o", grandfatheredId), ("@c", Feature));

        try
        {
            await _root.Ok(_root.Put($"/api/system/features/{Feature}/status", new { status = "ComingSoon" }), "ComingSoon");

            var soon = await StateAsync(plain);
            soon.Status.Should().Be("ComingSoon");
            soon.Usable.Should().BeFalse();
            soon.Listed.Should().BeFalse("enabledFeatureCodes lists usable features only");
            soon.IncludedInPlan.Should().BeTrue("the badge shows only for features the plan includes");
            (await plain.Get(Connection)).Status.Should().Be(HttpStatusCode.Forbidden);

            (await grandfathered.Get(Connection)).Status.Should().Be(HttpStatusCode.OK, "a grandfathered organization keeps what it had");
            (await StateAsync(grandfathered)).Usable.Should().BeTrue();

            await _root.Ok(_root.Put($"/api/system/features/{Feature}/status", new { status = "Live" }), "Live again");
            await _root.Ok(_root.Put($"/api/system/features/{Feature}/visibility", new { isVisible = false }), "hide");

            var hidden = await StateAsync(plain);
            hidden.IsVisible.Should().BeFalse();
            hidden.Usable.Should().BeFalse();
            (await plain.Get(Connection)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await StateAsync(grandfathered)).IsVisible.Should().BeTrue("visible = IsVisible OR grandfathered");
            (await grandfathered.Get(Connection)).Status.Should().Be(HttpStatusCode.OK);

            // Deprecated is not a restriction for an organization that holds the licence.
            await _root.Ok(_root.Put($"/api/system/features/{Feature}/visibility", new { isVisible = true }), "show");
            await _root.Ok(_root.Put($"/api/system/features/{Feature}/status", new { status = "Deprecated" }), "Deprecated");
            (await plain.Get(Connection)).Status.Should().Be(HttpStatusCode.OK);
            (await StateAsync(plain)).Status.Should().Be("Deprecated");
        }
        finally
        {
            await _root.Put($"/api/system/features/{Feature}/status", new { status = "Live" });
            await _root.Put($"/api/system/features/{Feature}/visibility", new { isVisible = true });
        }

        (await plain.Get(Connection)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task QuickBooks_connection_state_is_per_organization()
    {
        // Tokens, mappings and sync control are rows keyed by OrganizationId (unique per org + provider); the connection of one
        // organization is never visible to another. (QuickBooksAppKeysE2ETests covers the own-app keys the same way.)
        var (_, a, _) = await _root.SecondOrganizationAsync("FVGA");
        var (_, b, _) = await _root.SecondOrganizationAsync("FVGB");
        var sa = await a.Ok(a.Get(Connection), "A status");
        var sb = await b.Ok(b.Get(Connection), "B status");
        sa.B("isConnected").Should().BeFalse();
        sb.B("isConnected").Should().BeFalse();
    }
}
