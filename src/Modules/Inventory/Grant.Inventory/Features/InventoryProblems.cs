using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Grant.Inventory.Features;

/// <summary>The problem details the inventory's endpoints share.</summary>
internal static class InventoryProblems
{
    public static ValidationProblem EnvironmentNotDefined(EnvironmentName environment)
        => TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { ["environment"] = [$"The environment '{environment}' is not defined."] },
            title: "Environment not defined",
            detail: "An inventory administrator defines the environment and its kind before databases are registered in it.");

    public static Conflict<ProblemDetails> AlreadyRegistered(DatabaseId existing)
        => TypedResults.Conflict(new ProblemDetails
        {
            Title = "Database already registered",
            Detail = "A database with the same host, port and catalog is already in the inventory.",
            Status = StatusCodes.Status409Conflict,
            Extensions = { ["existing"] = InventoryRoutes.Database(existing) },
        });

    public static Conflict<ProblemDetails> Retired()
        => TypedResults.Conflict(new ProblemDetails
        {
            Title = "Database retired",
            Detail = "A retired database accepts no change; register it again to govern it anew.",
            Status = StatusCodes.Status409Conflict,
        });

    public static Conflict<ProblemDetails> ChangedConcurrently()
        => TypedResults.Conflict(new ProblemDetails
        {
            Title = "Database changed concurrently",
            Detail = "Someone else changed the database at the same time; read it again, then retry.",
            Status = StatusCodes.Status409Conflict,
        });
}
