// Générateur de hasard identique à RandomNumberGenerator de Godot 4 (PCG32), pour que la version
// Unity tire exactement les mêmes dés que la version Godot avec la même graine.
namespace Cantine
{
    public sealed class GodotRng
    {
        const ulong DefaultInc = 1442695040888963407UL;
        const ulong Mult = 6364136223846793005UL;
        ulong state, inc;
        public ulong Seed { get; private set; }

        public GodotRng(ulong seed = 0) { SetSeed(seed); }

        public ulong State { get => state; set => state = value; }

        public void SetSeed(ulong seed)
        {
            Seed = seed;
            state = 0; inc = (DefaultInc << 1) | 1;
            Next(); state += seed; Next();
        }

        public uint Next()
        {
            ulong old = state;
            state = unchecked(old * Mult + inc);
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        uint Bounded(uint bound)
        {
            uint threshold = unchecked((uint)(-(int)bound)) % bound;
            while (true) { uint r = Next(); if (r >= threshold) return r % bound; }
        }

        public int RandiRange(int from, int to)
        {
            if (from == to) return from;
            int lo = from < to ? from : to;
            return (int)(Bounded((uint)System.Math.Abs(from - to) + 1U)) + lo;
        }

        /// randf() de Godot : un premier tirage fixe l'exposant (zéros de tête), un second la mantisse.
        /// Le résultat est un flottant simple précision, rendu en double comme dans GDScript.
        public double Randf()
        {
            uint exp = Next();
            if (exp == 0) return 0;
            float mant = (float)(Next() | 0x80000001u);
            int clz = 0;
            while ((exp & 0x80000000u) == 0) { exp <<= 1; clz++; }
            // Multiplication par une puissance de deux : exacte, comme ldexpf.
            return (double)(float)((double)mant * System.Math.Pow(2.0, -32 - clz));
        }
    }
}
