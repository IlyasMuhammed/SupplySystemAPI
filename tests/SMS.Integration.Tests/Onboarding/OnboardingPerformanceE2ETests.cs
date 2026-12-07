using System.Diagnostics;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;
using Xunit.Abstractions;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — row 350: the full PK+Trading apply (every category, D-11 synchronous) under 10 s on LocalDB, plus the demo load
/// (row 352) measured in the same warm host. The 5,000-product import (row 351) is in <see cref="OnboardingImportE2ETests"/>.
/// The first apply of the host is a warm-up (EF model build, JIT) and is reported but not judged.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingPerformanceE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingPerformanceE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;
    private readonly ITestOutputHelper _out;

    public OnboardingPerformanceE2ETests(SapWebApplicationFactory factory, ITestOutputHelper output)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50P");
        _out = output;
    }

    [Fact]
    public async Task Apply_full_pk_trading_pack_under_10s_and_demo_load_under_15s()
    {
        var warm = await _root.NewOrgAsync("WARM");
        var sw = Stopwatch.StartNew();
        await warm.K.ApplyOkAsync();
        _out.WriteLine($"PERF warm-up apply (cold host) = {sw.Elapsed.TotalSeconds:0.0} s");

        var o = await _root.NewOrgAsync("PERF");
        sw.Restart();
        var results = await o.K.ApplyOkAsync();
        var apply = sw.Elapsed;
        _out.WriteLine($"PERF row 350: full PK+Trading apply ({results.Count} categories) = {apply.TotalSeconds:0.0} s");

        sw.Restart();
        await o.K.Ok(o.K.Post($"{Ob.SampleData}/load"), "demo load");
        var demo = sw.Elapsed;
        _out.WriteLine($"PERF row 352: demo load = {demo.TotalSeconds:0.0} s");

        apply.Should().BeLessThan(TimeSpan.FromSeconds(10), "row 350");
        demo.Should().BeLessThan(TimeSpan.FromSeconds(15), "row 352");
    }
}
