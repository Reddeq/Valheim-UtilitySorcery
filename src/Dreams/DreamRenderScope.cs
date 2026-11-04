using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamRenderChange { None, Suspend, Resume, End }
    // Callback ordering only; the controller owns the live graphics snapshot.
    internal sealed class DreamRenderScope<T> where T : class
    {
        private readonly List<T> stack = new List<T>();
        private T main;
        internal int Frame { get; private set; }
        internal int Depth => stack.Count;
        private bool Visible => stack.Count > 0 && ReferenceEquals(stack[stack.Count - 1], main);
        internal void Begin(T camera, int frame) { Clear(); main = camera; Frame = frame; stack.Add(camera); }
        internal DreamRenderChange Enter(T camera)
        {
            bool before = Visible; stack.Add(camera);
            return before == Visible ? DreamRenderChange.None : Visible ? DreamRenderChange.Resume : DreamRenderChange.Suspend;
        }
        internal DreamRenderChange Exit(T camera)
        {
            int index = stack.FindLastIndex(c => ReferenceEquals(c, camera));
            if (index < 0) return DreamRenderChange.None;
            bool before = Visible;
            // A parent completion also closes children whose post callback was lost.
            stack.RemoveRange(index, stack.Count - index);
            if (stack.Count == 0) return DreamRenderChange.End;
            return before == Visible ? DreamRenderChange.None : Visible ? DreamRenderChange.Resume : DreamRenderChange.Suspend;
        }
        internal void Clear() { stack.Clear(); main = null; }
    }
    internal sealed class DreamWeatherStamp<T> where T : class
    {
        private object owner;
        private T environment;
        private T[] array, elements;
        private T cloud, rain, underside;
        private double expires;
        internal bool Matches(object currentOwner, T currentEnvironment, T[] particles, T a, T b, T c, double now)
        {
            if (now >= expires || !ReferenceEquals(owner, currentOwner) || !ReferenceEquals(environment, currentEnvironment)
                || !ReferenceEquals(array, particles) || !ReferenceEquals(cloud, a) || !ReferenceEquals(rain, b) || !ReferenceEquals(underside, c)) return false;
            if (particles == null) return elements == null;
            if (elements == null || particles.Length != elements.Length) return false;
            for (int i = 0; i < elements.Length; i++) if (!ReferenceEquals(elements[i], particles[i])) return false;
            return true;
        }
        internal void Capture(object currentOwner, T currentEnvironment, T[] particles, T a, T b, T c, double now)
        {
            owner = currentOwner; environment = currentEnvironment; array = particles; elements = particles == null ? null : (T[])particles.Clone();
            cloud = a; rain = b; underside = c; expires = now + 1;
        }
    }
}
