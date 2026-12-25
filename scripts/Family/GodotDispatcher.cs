using System;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;

namespace GoodGulp.Family;

/// <summary>Runs the client's callbacks on Godot's main thread.</summary>
public sealed class GodotDispatcher : IFamilyDispatcher
{
    public Task InvokeAsync(Func<Task> action)
    {
        if (OS.GetThreadCallerId() == OS.GetMainThreadId())
            return action();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Callable.From(() => { _ = RunAsync(action, done); }).CallDeferred();
        return done.Task;
    }

    private static async Task RunAsync(Func<Task> action, TaskCompletionSource done)
    {
        try
        {
            await action();
            done.SetResult();
        }
        catch (Exception e)
        {
            done.SetException(e);
        }
    }
}
