using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;

namespace Grant.UnitTests.Inventory;

public sealed class DeploymentEnvironmentTests
{
    [Fact]
    public void Define_should_keep_the_name_and_kind()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("staging-eu"), EnvironmentKind.NonProduction);

        environment.Name.Should().Be(EnvironmentName.Create("staging-eu"));
        environment.Kind.Should().Be(EnvironmentKind.NonProduction);
    }

    [Fact]
    public void Define_should_throw_when_kind_is_unknown()
    {
        var define = () => DeploymentEnvironment.Define(EnvironmentName.Create("staging"), (EnvironmentKind)42);

        define.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }

    [Fact]
    public void Classify_should_change_the_kind()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("demo"), EnvironmentKind.NonProduction);

        environment.Classify(EnvironmentKind.Production);

        environment.Kind.Should().Be(EnvironmentKind.Production);
    }

    [Fact]
    public void Classify_should_throw_when_kind_is_unknown()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("demo"), EnvironmentKind.NonProduction);

        var classify = () => environment.Classify((EnvironmentKind)0);

        classify.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }
}
