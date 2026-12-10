using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.Inventory;

public sealed class DeploymentEnvironmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly InventoryChange Change = new(UserId.Create("alice"), Now);

    [Fact]
    public void Define_should_keep_the_name_and_kind()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("staging-eu"), EnvironmentKind.NonProduction, Change);

        environment.Name.Should().Be(EnvironmentName.Create("staging-eu"));
        environment.Kind.Should().Be(EnvironmentKind.NonProduction);
    }

    [Fact]
    public void Define_should_throw_when_kind_is_unknown()
    {
        var define = () => DeploymentEnvironment.Define(EnvironmentName.Create("staging"), (EnvironmentKind)42, Change);

        define.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }

    [Fact]
    public void Classify_should_change_the_kind()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("demo"), EnvironmentKind.NonProduction, Change);

        environment.Classify(EnvironmentKind.Production, Change);

        environment.Kind.Should().Be(EnvironmentKind.Production);
    }

    [Fact]
    public void Classify_should_throw_when_kind_is_unknown()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("demo"), EnvironmentKind.NonProduction, Change);

        var classify = () => environment.Classify((EnvironmentKind)0, Change);

        classify.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }
}
