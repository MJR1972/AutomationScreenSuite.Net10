namespace AutomationScreenCapture.Harness.Services;

public interface IWindowVisibilityService
{
    Task<T> HideMainWindowWhileAsync<T>(Func<Task<T>> action, bool hideWindow);
}
