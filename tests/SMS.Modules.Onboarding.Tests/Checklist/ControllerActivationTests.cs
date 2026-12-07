using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Checklist;

/// <summary>MVC's controller activator only uses public constructors; an internal one fails at request time, not in a unit test.</summary>
public sealed class ControllerActivationTests
{
    [Fact]
    public void Every_onboarding_controller_has_a_public_constructor()
    {
        var controllers = typeof(SMS.Modules.Onboarding.Checklist.OnboardingChecklistController).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t)).ToList();

        controllers.Should().NotBeEmpty();
        controllers.Where(t => t.GetConstructors().Length == 0).Select(t => t.Name).Should().BeEmpty();
    }
}
