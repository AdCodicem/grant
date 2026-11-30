namespace Grant.SharedKernel.Modules;

/// <summary>Conventions shared by every module's HTTP endpoints.</summary>
public static class ModuleEndpoints
{
    /// <summary>The prefix of every API route; module groups live under it (<c>/api/inventory</c>).</summary>
    public const string ApiPrefix = "/api";
}
