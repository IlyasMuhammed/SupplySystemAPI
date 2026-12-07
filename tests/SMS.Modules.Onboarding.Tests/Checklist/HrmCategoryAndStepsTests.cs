using FluentAssertions;
using SMS.Modules.Onboarding.Checklist;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Checklist;

/// <summary>A50 D-30 / D-90 / D-94 — what the onboarding module itself knows about the HRM round.</summary>
public sealed class HrmCategoryAndStepsTests
{
    [Fact]
    public void HRM_is_the_last_category_of_the_apply_order()
    {
        SetupCategories.ApplyOrder.Should().HaveCount(14);
        SetupCategories.ApplyOrder[^1].Should().Be(SetupCategories.Hrm);
        SetupCategories.ApplyOrder.Distinct().Should().HaveCount(14);
    }

    [Fact]
    public void The_hrm_steps_are_in_the_checklist_and_only_show_with_the_module_on()
    {
        var hrm = ChecklistCatalog.Steps.Where(s => s.StepCode.StartsWith("HRM_")).ToList();
        hrm.Select(s => s.StepCode).Should().BeEquivalentTo(OnboardingStepCodes.HrmSetup, OnboardingStepCodes.HrmAddEmployee, OnboardingStepCodes.HrmVerifyTax);
        hrm.Should().OnlyContain(s => s.RequiresModule == ModuleCodes.Hrm && s.Link.StartsWith("/portal/pages/hrm/"));
        ChecklistCatalog.Steps.Select(s => s.StepCode).Should().OnlyHaveUniqueItems().And.OnlyContain(c => c.Length <= 40);
        ChecklistCatalog.Steps.Select(s => s.SortOrder).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void The_payslip_email_template_type_is_a_known_type_with_placeholders()
    {
        EmailTemplateTypes.All.Should().Contain(EmailTemplateTypes.PayslipSent);
        SMS.Modules.Onboarding.Templates.PlaceholderCatalog.ForEmail(EmailTemplateTypes.PayslipSent).Select(p => p.Token)
            .Should().Contain(["{EmployeeName}", "{PayPeriod}", "{NetPay}", "{CurrencyCode}"]);
    }
}
