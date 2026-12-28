namespace Backend.Services;

/// <summary>
/// Which actions the agent may run on its own. The rule is kept in code, outside the model: the model can suggest
/// an action, but only this check decides whether it runs now or waits for a person.
/// </summary>
public static class ToolPermissions
{
    private static readonly HashSet<string> RunsAlone = new() { "file", "email_supplier" };

    public static bool RunsWithoutApproval(string action) => RunsAlone.Contains(action);
}
