using EfcToXamarinAndroid.Core;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests;

public class ObligationScheduleCalculatorTests
{
    [Fact]
    public void Build_Annuity_UsesFixedPaymentAndPaysOffPrincipal()
    {
        var firstPaymentDate = new DateTime(2026, 12, 31);

        var schedule = ObligationScheduleCalculator.Build(
            10_000m,
            12m,
            RepaymentMethod.Annuity,
            firstPaymentDate,
            12);

        schedule.Should().HaveCount(12);
        schedule[0].InterestAmount.Should().Be(100m);
        schedule[0].Amount.Should().Be(888.49m);
        schedule.Sum(x => x.PrincipalAmount).Should().Be(10_000m);
        schedule[^1].DueDate.Should().Be(new DateTime(2027, 11, 30));
        schedule[^1].PrincipalAmount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Build_Differentiated_UsesEqualPrincipalAndDecliningInterest()
    {
        var schedule = ObligationScheduleCalculator.Build(
            1_000m,
            12m,
            RepaymentMethod.Differentiated,
            new DateTime(2026, 12, 15),
            3);

        schedule.Select(x => x.PrincipalAmount).Should().Equal(333.33m, 333.33m, 333.34m);
        schedule.Select(x => x.InterestAmount).Should().Equal(10m, 6.67m, 3.33m);
        schedule.Sum(x => x.PrincipalAmount).Should().Be(1_000m);
    }

    [Fact]
    public void Build_ZeroInterest_UsesEqualPrincipalPayments()
    {
        var schedule = ObligationScheduleCalculator.Build(
            100m,
            0m,
            RepaymentMethod.Annuity,
            new DateTime(2026, 12, 1),
            3);

        schedule.Sum(x => x.PrincipalAmount).Should().Be(100m);
        schedule.Sum(x => x.InterestAmount).Should().Be(0m);
        schedule.Select(x => x.Amount).Should().Equal(33.33m, 33.33m, 33.34m);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(100, -1, 1)]
    [InlineData(100, 0, 0)]
    [InlineData(100, 0, 601)]
    public void Build_RejectsInvalidScheduleInputs(decimal principal, decimal rate, int term)
    {
        var act = () => ObligationScheduleCalculator.Build(
            principal,
            rate,
            RepaymentMethod.Annuity,
            DateTime.Today,
            term);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Build_RejectsFlexibleRepaymentMethod()
    {
        var act = () => ObligationScheduleCalculator.Build(
            100m,
            0m,
            RepaymentMethod.Flexible,
            DateTime.Today,
            1);

        act.Should().Throw<ArgumentException>();
    }
}
