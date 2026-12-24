namespace DshScreenKit
{
    // Only a child process may invoke these providers. A provider owns any
    // application-specific checks in addition to the common foreground checks.
    internal interface ISelectionProvider
    {
        SelectionResult Read(SelectionRequest request);
    }
}
