using System;
namespace ReddeqsUtilitySorcery.Dreams
{
    // SplitMix64: every seed is a valid counter, including zero. No global RNG.
    internal sealed class DreamRandom
    {
        private ulong state;
        internal DreamRandom(ulong seed) {state=seed;}
        internal ulong Next64()
        {
            unchecked
            {
                ulong value=(state+=0x9E3779B97F4A7C15UL);
                value=(value^(value>>30))*0xBF58476D1CE4E5B9UL;
                value=(value^(value>>27))*0x94D049BB133111EBUL;
                return value^(value>>31);
            }
        }
        internal int Next(int count)
        {
            if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));
            uint bound=(uint)count,threshold=unchecked(0u-bound)%bound,value;
            do {value=(uint)(Next64()>>32);}while(value<threshold);
            return (int)(value%bound);
        }
    }
}
