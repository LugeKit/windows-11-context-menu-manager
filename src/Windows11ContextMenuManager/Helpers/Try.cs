using System.Diagnostics;

namespace Windows11ContextMenuManager.Helpers;

public static class Try
{
    public static void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Handle(e);
        }
    }

    public static async Task Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            Handle(e);
        }
    }

    public static void Handle(Exception e)
    {
        Debug.WriteLine(e);
    }
}