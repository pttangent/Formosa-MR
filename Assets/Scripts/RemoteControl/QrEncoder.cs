using System;
using System.Collections.Generic;
using System.Text;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Minimal QR code encoder (byte mode, error correction M, versions 1-10) for the pairing URL shown in the headset.
    /// Follows ISO/IEC 18004; structure after Nayuki's reference generator. Returns modules[y, x], true = dark.
    /// </summary>
    public static class QrEncoder
    {
        // ECC level M, index = version (1..10)
        static readonly int[] EccPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] NumBlocks = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
        const int MaxVersion = 10;
        const int FormatBitsM = 0;

        public static bool[,] Encode(string text, int forceMask = -1)
        {
            var data = Encoding.UTF8.GetBytes(text);
            int version = 1;
            for (; version <= MaxVersion; version++)
                if (4 + CountBits(version) + data.Length * 8 <= DataCodewords(version) * 8) break;
            if (version > MaxVersion) throw new ArgumentException($"QR text too long ({data.Length} bytes)");

            // bit stream
            var bits = new List<bool>();
            Append(bits, 0b0100, 4);
            Append(bits, data.Length, CountBits(version));
            foreach (var b in data) Append(bits, b, 8);
            int capacity = DataCodewords(version) * 8;
            Append(bits, 0, Math.Min(4, capacity - bits.Count));
            Append(bits, 0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);
            var codewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) codewords[i >> 3] |= (byte)(0x80 >> (i & 7));

            var q = new Builder(version);
            q.DrawFunctionPatterns();
            q.DrawCodewords(AddEccAndInterleave(codewords, version));

            int mask = forceMask;
            if (mask < 0)
            {
                int best = int.MaxValue;
                for (int m = 0; m < 8; m++)
                {
                    q.ApplyMask(m); q.DrawFormatBits(m);
                    int p = q.Penalty();
                    if (p < best) { best = p; mask = m; }
                    q.ApplyMask(m);
                }
            }
            q.ApplyMask(mask);
            q.DrawFormatBits(mask);
            return q.Modules;
        }

        static int CountBits(int version) => version <= 9 ? 8 : 16;

        static int RawDataModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (25 * numAlign - 10) * numAlign - 55;
                if (ver >= 7) result -= 36;
            }
            return result;
        }

        static int DataCodewords(int ver) => RawDataModules(ver) / 8 - EccPerBlock[ver] * NumBlocks[ver];

        static void Append(List<bool> bits, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0);
        }

        static byte[] AddEccAndInterleave(byte[] data, int ver)
        {
            int numBlocks = NumBlocks[ver], blockEccLen = EccPerBlock[ver];
            int rawCodewords = RawDataModules(ver) / 8;
            int numShortBlocks = numBlocks - rawCodewords % numBlocks;
            int shortBlockLen = rawCodewords / numBlocks;
            var divisor = RsDivisor(blockEccLen);
            var blocks = new List<byte[]>();
            for (int i = 0, k = 0; i < numBlocks; i++)
            {
                int datLen = shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1);
                var dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen); k += datLen;
                var ecc = RsRemainder(dat, divisor);
                var block = new byte[shortBlockLen + 1];
                Array.Copy(dat, 0, block, 0, datLen);
                // short blocks carry one dummy byte before the ECC so all blocks line up
                Array.Copy(ecc, 0, block, block.Length - blockEccLen, blockEccLen);
                blocks.Add(block);
            }
            var result = new List<byte>(rawCodewords);
            for (int i = 0; i < blocks[0].Length; i++)
                for (int j = 0; j < blocks.Count; j++)
                    if (i != shortBlockLen - blockEccLen || j >= numShortBlocks) result.Add(blocks[j][i]);
            return result.ToArray();
        }

        static byte[] RsDivisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = (byte)RsMul(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = RsMul(root, 0x02);
            }
            return result;
        }

        static byte[] RsRemainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (var b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= (byte)RsMul(divisor[i], factor);
            }
            return result;
        }

        static int RsMul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z & 0xFF;
        }

        sealed class Builder
        {
            public readonly bool[,] Modules;
            readonly bool[,] isFunction;
            readonly int size, version;

            public Builder(int ver)
            {
                version = ver; size = ver * 4 + 17;
                Modules = new bool[size, size];
                isFunction = new bool[size, size];
            }

            void Set(int x, int y, bool dark) { Modules[y, x] = dark; isFunction[y, x] = true; }

            public void DrawFunctionPatterns()
            {
                for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
                Finder(3, 3); Finder(size - 4, 3); Finder(3, size - 4);
                var pos = AlignmentPositions();
                int n = pos.Length;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        if (!(i == 0 && j == 0 || i == 0 && j == n - 1 || i == n - 1 && j == 0)) Alignment(pos[i], pos[j]);
                DrawFormatBits(0);
                DrawVersion();
            }

            int[] AlignmentPositions()
            {
                if (version == 1) return new int[0];
                int numAlign = version / 7 + 2;
                int step = (version * 8 + numAlign * 3 + 5) / (numAlign * 4 - 4) * 2;
                var result = new int[numAlign];
                result[0] = 6;
                for (int i = numAlign - 1, p = size - 7; i >= 1; i--, p -= step) result[i] = p;
                return result;
            }

            void Finder(int x, int y)
            {
                for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int dist = Math.Max(Math.Abs(dx), Math.Abs(dy)), xx = x + dx, yy = y + dy;
                        if (xx >= 0 && xx < size && yy >= 0 && yy < size) Set(xx, yy, dist != 2 && dist != 4);
                    }
            }

            void Alignment(int x, int y)
            {
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        Set(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

            public void DrawFormatBits(int mask)
            {
                int data = FormatBitsM << 3 | mask, rem = data;
                for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
                int bits = (data << 10 | rem) ^ 0x5412;
                for (int i = 0; i <= 5; i++) Set(8, i, Bit(bits, i));
                Set(8, 7, Bit(bits, 6)); Set(8, 8, Bit(bits, 7)); Set(7, 8, Bit(bits, 8));
                for (int i = 9; i < 15; i++) Set(14 - i, 8, Bit(bits, i));
                for (int i = 0; i < 8; i++) Set(size - 1 - i, 8, Bit(bits, i));
                for (int i = 8; i < 15; i++) Set(8, size - 15 + i, Bit(bits, i));
                Set(8, size - 8, true);
            }

            void DrawVersion()
            {
                if (version < 7) return;
                int rem = version;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = version << 12 | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool b = Bit(bits, i);
                    int a = size - 11 + i % 3, c = i / 3;
                    Set(a, c, b); Set(c, a, b);
                }
            }

            static bool Bit(int x, int i) => ((x >> i) & 1) != 0;

            public void DrawCodewords(byte[] data)
            {
                int i = 0;
                for (int right = size - 1; right >= 1; right -= 2)
                {
                    if (right == 6) right = 5;
                    for (int vert = 0; vert < size; vert++)
                        for (int j = 0; j < 2; j++)
                        {
                            int x = right - j;
                            bool upward = ((right + 1) & 2) == 0;
                            int y = upward ? size - 1 - vert : vert;
                            if (!isFunction[y, x] && i < data.Length * 8)
                            {
                                Modules[y, x] = Bit(data[i >> 3], 7 - (i & 7));
                                i++;
                            }
                        }
                }
            }

            public void ApplyMask(int m)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        bool invert;
                        switch (m)
                        {
                            case 0: invert = (x + y) % 2 == 0; break;
                            case 1: invert = y % 2 == 0; break;
                            case 2: invert = x % 3 == 0; break;
                            case 3: invert = (x + y) % 3 == 0; break;
                            case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                            case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                            case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                            default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                        }
                        if (invert && !isFunction[y, x]) Modules[y, x] = !Modules[y, x];
                    }
            }

            /// <summary>Spec penalty rules N1..N4 (only used to pick the most readable mask).</summary>
            public int Penalty()
            {
                int score = 0;
                for (int pass = 0; pass < 2; pass++)
                    for (int a = 0; a < size; a++)
                    {
                        int run = 1;
                        for (int b = 1; b < size; b++)
                        {
                            bool cur = pass == 0 ? Modules[a, b] : Modules[b, a];
                            bool prev = pass == 0 ? Modules[a, b - 1] : Modules[b - 1, a];
                            if (cur == prev) run++;
                            else { if (run >= 5) score += run - 2; run = 1; }
                        }
                        if (run >= 5) score += run - 2;
                        // N3: 1:1:3:1:1 finder-like pattern with 4 light modules on a side
                        for (int b = 0; b + 10 < size; b++)
                        {
                            bool M(int k) => pass == 0 ? Modules[a, b + k] : Modules[b + k, a];
                            bool core = M(4) && !M(5) && M(6) && M(7) && M(8) && !M(9) && M(10);
                            bool core2 = M(0) && !M(1) && M(2) && M(3) && M(4) && !M(5) && M(6);
                            if (core && !M(0) && !M(1) && !M(2) && !M(3)) score += 40;
                            if (core2 && !M(7) && !M(8) && !M(9) && !M(10)) score += 40;
                        }
                    }
                int dark = 0;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        if (Modules[y, x]) dark++;
                        if (x + 1 < size && y + 1 < size)
                        {
                            bool c = Modules[y, x];
                            if (c == Modules[y, x + 1] && c == Modules[y + 1, x] && c == Modules[y + 1, x + 1]) score += 3;
                        }
                    }
                int total = size * size;
                score += Math.Abs(dark * 20 - total * 10) / total * 10;
                return score;
            }
        }
    }
}
