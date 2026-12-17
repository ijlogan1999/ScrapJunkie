namespace ScrapCircuit.Sim
{
    /// <summary>Input bit flags. Directions are absolute (screen left/right), not facing-relative.</summary>
    public static class Btn
    {
        public const int Up = 1, Down = 2, Left = 4, Right = 8, L = 16, M = 32, H = 64, S = 128;
        public const int Attack = L | M | H | S;
        public const int Dir = Up | Down | Left | Right;
    }

    /// <summary>One player's input for one simulation frame. This is the only thing that drives the sim.</summary>
    public struct InputFrame
    {
        public ushort Bits;
        public InputFrame(int bits) { Bits = (ushort)bits; }
        public static readonly InputFrame None = new InputFrame(0);
        public bool Has(int b) { return (Bits & b) == b; }
        public static implicit operator InputFrame(int bits) { return new InputFrame(bits); }
    }

    /// <summary>Integer (fixed-point) math helpers. Positions are mm, ratios are permille.</summary>
    public static class Fx
    {
        public static int Abs(int v) { return v < 0 ? -v : v; }
        public static int Sign(int v) { return v > 0 ? 1 : v < 0 ? -1 : 0; }
        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
        public static int Min(int a, int b) { return a < b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static int Permille(int v, int permille) { return (int)((long)v * permille / 1000); }
        public static int PopCount(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }
        public static int Sqrt(long v)
        {
            if (v <= 0) return 0;
            long r = 0, bit = 1L << 62;
            while (bit > v) bit >>= 2;
            while (bit != 0)
            {
                if (v >= r + bit) { v -= r + bit; r = (r >> 1) + bit; }
                else r >>= 1;
                bit >>= 2;
            }
            return (int)r;
        }
    }

    public struct Rect
    {
        public int X0, Y0, X1, Y1;
        public Rect(int x0, int y0, int x1, int y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        public bool Overlaps(Rect o) { return X0 < o.X1 && o.X0 < X1 && Y0 < o.Y1 && o.Y0 < Y1; }
        /// <summary>Box authored facing +1 as [forward offset, y offset, width, height], mirrored by facing.</summary>
        public static Rect FromBox(int px, int py, int facing, int bx, int by, int bw, int bh)
        {
            int x0 = facing >= 0 ? px + bx : px - bx - bw;
            return new Rect(x0, py + by, x0 + bw, py + by + bh);
        }
    }
}
