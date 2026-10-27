using System;

namespace ReddeqsUtilitySorcery.Skills
{
    // This is a conversion of the native state, not a separately persisted XP counter.
    public static class SkillProgressMath
    {
        public static double Total(float level, float accumulator, Func<int, double> requirement)
        {
            if (float.IsNaN(level) || float.IsInfinity(level) || level < 0 || level > 100
                || float.IsNaN(accumulator) || float.IsInfinity(accumulator) || accumulator < 0)
                throw new ArgumentOutOfRangeException(nameof(level), "Invalid native skill state.");
            var whole = (int)Math.Floor(level);
            double total = 0;
            for (var i = 0; i < whole; i++) total += requirement(i);
            if (whole < 100) total += (level - whole) * requirement(whole) + accumulator;
            return total;
        }
    }
}
