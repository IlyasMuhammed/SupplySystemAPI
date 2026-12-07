using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — the onboarding checklist (D-28: signals polled on read + an after-commit hook, persisted, never unticked).
/// TS-50-022 / TS-50-023 / BR-50-014.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingChecklistE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingChecklistE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingChecklistE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50C");
    }

    private static async Task<JsonElement> ChecklistAsync(SapKit k) => await k.Ok(k.Get(Ob.Checklist), "checklist");

    private static JsonElement Step(JsonElement list, string code) => Ob.Rows(list).Single(s => s.S("stepCode") == code);

    private static bool Done(JsonElement step) =>
        (step.Has("completed") && step.B("completed")) || (step.Has("completedAt") && !step.IsNull("completedAt"));

    // ── TS-50-022 / BR-50-014 ────────────────────────────────────────────────────

    [Fact]
    public async Task Creating_the_first_customer_ticks_the_step_and_demo_customers_do_not()
    {
        var o = await _root.NewOrgAsync("CHK");
        var k = o.K;
        var list = await ChecklistAsync(k);
        Ob.Rows(list).Select(s => s.S("stepCode")).Should().Contain(["COMPLETE_SETUP", "ADD_CUSTOMER", "ADD_PRODUCT", "ADD_SUPPLIER", "CREATE_SO", "CREATE_PO"]);
        Done(Step(list, "ADD_CUSTOMER")).Should().BeFalse("the walk-in customer the org is provisioned with does not count");

        await k.Ok(k.Post($"{Ob.SampleData}/load"), "demo data");
        Done(Step(await ChecklistAsync(k), "ADD_CUSTOMER")).Should().BeFalse("demo customers never tick a step (D-28)");
        Done(Step(await ChecklistAsync(k), "ADD_PRODUCT")).Should().BeFalse("demo products never tick a step");

        await k.CreateCustomerAsync("First real customer");
        var after = Step(await ChecklistAsync(k), "ADD_CUSTOMER");
        Done(after).Should().BeTrue($"the step auto-completes — {J.Short(after)}");
        after.B("autoCompleted").Should().BeTrue();

        // Never unticked: the step stays done once persisted, even with the demo data gone.
        await k.Ok(k.Delete(Ob.SampleData), "clean up demo data");
        Done(Step(await ChecklistAsync(k), "ADD_CUSTOMER")).Should().BeTrue();

        await k.ApplyOkAsync();
        Done(Step(await ChecklistAsync(k), "COMPLETE_SETUP")).Should().BeTrue("the wizard's completion ticks COMPLETE_SETUP");
    }

    [Fact]
    public async Task A_step_can_be_completed_by_hand()
    {
        var o = await _root.NewOrgAsync("MAN");
        var k = o.K;
        await k.Ok(k.Post($"{Ob.Checklist}/steps/CONNECT_QB/complete"), "tick by hand");
        var step = Step(await ChecklistAsync(k), "CONNECT_QB");
        Done(step).Should().BeTrue();
        step.B("autoCompleted").Should().BeFalse();
    }

    // ── TS-50-023 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dismissing_hides_the_widget()
    {
        var o = await _root.NewOrgAsync("DIS");
        var k = o.K;
        (await ChecklistAsync(k)).B("dismissed").Should().BeFalse();
        await k.Ok(k.Post($"{Ob.Checklist}/dismiss"), "dismiss");
        (await ChecklistAsync(k)).B("dismissed").Should().BeTrue("TS-50-023: the dashboard widget reads this");

        // Another organization's checklist is its own.
        var other = await _root.NewOrgAsync("DIS2");
        (await ChecklistAsync(other.K)).B("dismissed").Should().BeFalse();
    }
}
