using System;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamRenderLifecycleChecks
{
    internal static void Run(Action<bool, string> check)
    {
        object main = new object(), auxiliary = new object(), other = new object();
        var scope = new DreamRenderScope<object>();
        scope.Begin(main, 1); check(scope.Exit(main) == DreamRenderChange.End && scope.Depth == 0, "Main completion closes its render scope");
        scope.Begin(main, 2);
        check(scope.Enter(auxiliary) == DreamRenderChange.Suspend && scope.Depth == 2, "Nested auxiliary camera suspends visuals without discarding the main snapshot");
        check(scope.Exit(auxiliary) == DreamRenderChange.Resume && scope.Depth == 1, "Auxiliary completion resumes the main atmosphere");
        check(scope.Exit(main) == DreamRenderChange.End, "Main closes after auxiliary rendering");
        check(scope.Exit(auxiliary) == DreamRenderChange.None, "Auxiliary callback before a main scope changes nothing");
        scope.Begin(main, 3); scope.Enter(main);
        check(scope.Exit(main) == DreamRenderChange.None && scope.Depth == 1, "Reentrant main render retains the outer scope");
        check(scope.Exit(main) == DreamRenderChange.End, "Reentrant main restores only at the outer completion");
        scope.Begin(main, 4); scope.Enter(auxiliary); scope.Enter(other); scope.Enter(main);
        check(scope.Exit(main) == DreamRenderChange.Suspend && scope.Exit(other) == DreamRenderChange.None
            && scope.Exit(auxiliary) == DreamRenderChange.Resume && scope.Exit(main) == DreamRenderChange.End, "Arbitrary nested camera sequence restores each parent context");
        scope.Begin(main, 5); scope.Enter(auxiliary);
        check(scope.Exit(main) == DreamRenderChange.End && scope.Depth == 0, "Parent completion recovers a missing auxiliary post callback");
        foreach (var reason in new[] { "application exception", "controller destruction", "cancelled teleport", "Arena to Dungeon", "Arena to Arena", "wake", "death", "disconnect", "world change", "generation failure" })
        {
            scope.Begin(main, 6); scope.Enter(auxiliary); scope.Clear(); scope.Clear();
            check(scope.Depth == 0 && scope.Exit(main) == DreamRenderChange.None, "Forced/idempotent scope teardown: " + reason);
        }
        scope.Begin(main, 7); check(scope.Frame != 8, "Frame identity detects an abandoned main render before the next frame"); scope.Clear();
        scope.Begin(other, 8); check(scope.Exit(main) == DreamRenderChange.None && scope.Exit(other) == DreamRenderChange.End, "Old arena callbacks cannot close the new arena camera scope");
        var stamp = new DreamWeatherStamp<object>(); var env = new object(); var container = new object();
        var clouds = new object(); var rain = new object(); var underside = new object(); var particles = new[] { new object(), new object() };
        stamp.Capture(env, container, particles, clouds, rain, underside, 0);
        check(stamp.Matches(env, container, particles, clouds, rain, underside, .1), "Unchanged weather avoids a hierarchy traversal");
        var saved = particles[0]; particles[0] = new object();
        check(!stamp.Matches(env, container, particles, clouds, rain, underside, .2), "Same weather array with replaced element invalidates the renderer cache");
        particles[0] = saved;
        check(!stamp.Matches(env, container, (object[])particles.Clone(), clouds, rain, underside, .2), "Replacement weather array invalidates the cache");
        particles[1] = null;
        check(!stamp.Matches(env, container, particles, clouds, rain, underside, .2), "Removed particle container invalidates the cache");
        stamp.Capture(env, container, particles, clouds, rain, underside, 1);
        check(!stamp.Matches(env, container, particles, new object(), rain, underside, 1.1), "Replaced cloud renderer invalidates the cache");
        check(!stamp.Matches(env, new object(), particles, clouds, rain, underside, 1.1), "Replaced environment container invalidates the cache");
        check(!stamp.Matches(env, container, particles, clouds, rain, underside, 2), "Bounded rescan discovers renderer components added inside unchanged containers");
    }
}
