using Grant.Inventory.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Inventory.Features;

/// <summary>The problem details the inventory's endpoints share.</summary>
internal static class InventoryProblems
{
    public static ValidationProblem EnvironmentNotDefined(EnvironmentName environment)
        => TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { ["environment"] = [$"The environment '{environment}' is not defined."] },
            title: "Environment not defined",
            detail: "An inventory administrator defines the environment and its kind before databases are registered in it.");
}
