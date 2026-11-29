using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace CodeDesigner.Ps2.CheatEngine
{
    /// <summary>
    /// Converter for <b>GameShark PS2 Version 3+ / Xploder 4+ / Xterminator</b> cheat codes.
    /// <para>
    /// GS3 codes use the same <c>TTAAAAAA VVVVVVVV</c> hex layout as raw codes, but bits
    /// 25–27 of the address word hold the encryption key (0 = raw, 1–4 = ciphers, 7 = seed
    /// refresh). The ciphers permute bits or substitute bytes through four tables, shuffled by an
    /// adapted Mersenne Twister seeded from three 16-bit seeds. The second line of a two-line code
    /// (types 3 to 6) has its own cipher. Lines starting with <c>7</c> are GS5 verifiers, which
    /// decoding drops.
    /// </para>
    /// <para>
    /// The cipher state runs on from one code to the next, so <see cref="Decode"/> and
    /// <see cref="Encode"/> each start afresh from the converter's seeds.
    /// </para>
    /// <para>
    /// Ported to C# from <c>gs3.c</c> in the Omniconvert project
    /// (Copyright © 2004–2008 Pyriel; GPL v2 or later).
    /// </para>
    /// </summary>
    public sealed class GameSharkV3Converter : ICheatCodeConverter
    {
        // -----------------------------------------------------------------------
        // Mersenne Twister constants
        // -----------------------------------------------------------------------
        private const int    MtStateSize   = 624;
        private const int    MtRecOffset   = 397;
        private const uint   MtMaskB       = 0x9D2C5680;
        private const uint   MtMaskC       = 0xEFC60000;
        private const uint   MtSmask       = 0x80000000;
        private const uint   MtLmask       = 0x7FFFFFFF;
        private const uint   MtMultiplier  = 69069;
        private const uint   DecryptMask   = 0xF1FFFFFF;

        /// <summary>The key Omniconvert encrypts with by default ("second encryption used publicly").</summary>
        public const byte DefaultKey = 4;

        // Default half-word seeds (from omniconvert gs3.c gs3_hseeds)
        private static readonly ushort[] DefaultHSeeds = { 0x6C27, 0x1D38, 0x7FE1 };

        // Table sizes for the four substitution tables
        private static readonly int[] TableSizes = { 0x40, 0x39, 0x19, 0x100 };

        // Which table each cipher uses (omniconvert's GS3_CRYPT_* indices)
        private const int CryptX1 = 0; // second line of key 1 and 2 codes
        private const int Crypt2  = 1;
        private const int Crypt1  = 2;
        private const int Crypt3  = 3; // also key 4, and the second line of key 3 and 4 codes

        // -----------------------------------------------------------------------
        // Mersenne Twister implementation
        // -----------------------------------------------------------------------

        /// <summary>
        /// Fills the state table from <paramref name="seed"/>: each word takes its top half from one
        /// step of a linear congruential generator and its bottom half from the next.
        /// </summary>
        private static void MtInit(uint[] state, uint seed)
        {
            uint wseed = seed;
            for (int i = 0; i < MtStateSize; i++)
            {
                uint ms = wseed & 0xFFFF0000;
                wseed = wseed * MtMultiplier + 1;
                state[i] = ((wseed & 0xFFFF0000) >> 16) | ms;
                wseed = wseed * MtMultiplier + 1;
            }
        }

        private static readonly uint[] DecisionMatrix = { 0, 0x9908B0DF };

        /// <param name="passCount">Mutable pass-count cursor; callers own the state.</param>
        private static uint MtGetNum(uint[] state, ref int passCount)
        {
            if (passCount >= MtStateSize)
            {
                for (int i = 0; i < MtStateSize - MtRecOffset; i++)
                {
                    uint y = (state[i] & MtSmask) | (state[i + 1] & MtLmask);
                    state[i] = state[i + MtRecOffset] ^ (y >> 1) ^ DecisionMatrix[y & 1];
                }
                for (int i = MtStateSize - MtRecOffset; i < MtStateSize - 1; i++)
                {
                    uint y = (state[i] & MtSmask) | (state[i + 1] & MtLmask);
                    state[i] = state[i + (MtRecOffset - MtStateSize)] ^ (y >> 1) ^ DecisionMatrix[y & 1];
                }
                uint yLast = (state[MtStateSize - 1] & MtSmask) | (state[0] & MtLmask);
                state[MtStateSize - 1] = state[MtRecOffset - 1] ^ (yLast >> 1) ^ DecisionMatrix[yLast & 1];
                passCount = 0;
            }

            uint val = state[passCount++];
            val ^= (val >> 11);
            val ^= (val << 7) & MtMaskB;
            val ^= (val << 15) & MtMaskC;
            val ^= (val >> 18);
            return val;
        }

        // -----------------------------------------------------------------------
        // Seed table generation
        // -----------------------------------------------------------------------

        private static byte[] BuildByteSeedTable(ushort seed, int size)
        {
            var tbl = new byte[size];
            for (int i = 0; i < size; i++) tbl[i] = (byte)i;

            var mtState = new uint[MtStateSize];
            int passCount = MtStateSize;
            MtInit(mtState, seed);

            int passes = size * 2;
            while (passes-- > 0)
            {
                int idx1 = (int)(MtGetNum(mtState, ref passCount) % (uint)size);
                int idx2 = (int)(MtGetNum(mtState, ref passCount) % (uint)size);
                (tbl[idx1], tbl[idx2]) = (tbl[idx2], tbl[idx1]);
            }
            return tbl;
        }

        private static byte[] ReverseTable(byte[] src, int size)
        {
            var dst = new byte[size];
            for (int i = 0; i < size; i++) dst[src[i]] = (byte)i;
            return dst;
        }

        // -----------------------------------------------------------------------
        // Seed state
        // -----------------------------------------------------------------------

        private readonly ushort[] _initialHSeeds;
        private readonly ushort[] _hseeds = new ushort[3];
        private readonly byte[][] _encSeeds = new byte[4][];
        private readonly byte[][] _decSeeds = new byte[4][];
        private bool _lineTwo;
        private byte _xkey;

        /// <summary>
        /// Creates a converter with the default GS3 seeds (<c>0x6C27 / 0x1D38 / 0x7FE1</c>).
        /// </summary>
        public GameSharkV3Converter() : this(DefaultHSeeds[0], DefaultHSeeds[1], DefaultHSeeds[2]) { }

        /// <summary>Creates a converter with custom half-word seeds.</summary>
        public GameSharkV3Converter(ushort seed1, ushort seed2, ushort seed3)
        {
            _initialHSeeds = new[] { seed1, seed2, seed3 };
            Reset();
        }

        /// <summary>
        /// The key <see cref="Encode"/> encrypts every code with (1–7), or 0 to take each code's key
        /// from its own bits 25–27. Defaults to <see cref="DefaultKey"/>.
        /// </summary>
        public byte Key { get; init; } = DefaultKey;

        /// <summary>Omniconvert's <c>gs3Init</c>: the seeds and tables a list starts with.</summary>
        private void Reset()
        {
            Array.Copy(_initialHSeeds, _hseeds, 3);
            BuildSeeds(_hseeds[0]);
            _lineTwo = false;
            _xkey = 0;
        }

        /// <summary>Builds the four tables; only the first seed shapes them.</summary>
        private void BuildSeeds(ushort seed1)
        {
            for (int i = 0; i < 4; i++)
            {
                int shift = 5 - i;
                if (shift < 3) shift = 0;
                _encSeeds[i] = BuildByteSeedTable((ushort)(seed1 >> shift), TableSizes[i]);
                _decSeeds[i] = ReverseTable(_encSeeds[i], TableSizes[i]);
            }
        }

        /// <summary>
        /// A key 7 code rebuilds the tables from its low address half; the half-word seeds stay as
        /// they are, and the code itself is left unchanged.
        /// </summary>
        private void SeedRefresh(uint addr) => BuildSeeds((ushort)addr);

        // -----------------------------------------------------------------------
        // Cipher
        // -----------------------------------------------------------------------

        private static uint BytesToWord(byte a, byte b, byte c, byte d) =>
            ((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | d;
        private static uint BytesToHalf(byte a, byte b) => ((uint)a << 8) | b;
        private static byte GetByte(uint word, int num) => (byte)(word >> ((num - 1) * 8));

        /// <summary>Moves the bits of <paramref name="lo"/> (0–31) and <paramref name="hi"/> (32 up) by a table.</summary>
        private static (uint Hi, uint Lo) Permute(byte[] tbl, int size, uint hi, uint lo)
        {
            uint outHi = 0, outLo = 0;
            for (int i = 0; i < size; i++)
            {
                uint flag = i < 32 ? (lo >> i) & 1u : (hi >> (i - 32)) & 1u;
                if (flag == 0) continue;
                if (tbl[i] < 32) outLo |= 1u << tbl[i];
                else             outHi |= 1u << (tbl[i] - 32);
            }
            return (outHi, outLo);
        }

        private static uint Substitute(byte[] tbl, uint word) =>
            BytesToWord(tbl[GetByte(word, 4)], tbl[GetByte(word, 3)], tbl[GetByte(word, 2)], tbl[GetByte(word, 1)]);

        /// <summary>Decrypts one line. Returns <c>false</c> for a verifier line, which is dropped.</summary>
        private bool Gs3Decrypt(ref uint address, ref uint value)
        {
            uint h1 = _hseeds[1], h2 = _hseeds[2];

            // Second line of a two-line code type
            if (_lineTwo)
            {
                _lineTwo = false;
                switch (_xkey)
                {
                    case 1:
                    case 2:
                    {
                        var (hi, lo) = Permute(_decSeeds[CryptX1], TableSizes[CryptX1],
                                               address ^ (h1 << 2), value ^ (h1 << 13));
                        address = hi ^ (h2 << 3);
                        value   = lo ^ h2;
                        break;
                    }
                    case 3:
                    case 4:
                    {
                        var tbl = _decSeeds[Crypt3];
                        address = Substitute(tbl, address ^ (h1 << 3)) ^ (h2 << 16);
                        value   = Substitute(tbl, value ^ (h1 << 9)) ^ (h2 << 5);
                        break;
                    }
                }
                return true;
            }

            uint command = address & 0xFE000000;
            byte key = (byte)((address >> 25) & 0x7);
            if (command >= 0x30000000 && command <= 0x6FFFFFFF)
            {
                _lineTwo = true;
                _xkey = key;
            }

            if ((command >> 28) == 7) return false; // verifier line

            switch (key)
            {
                case 1:
                {
                    var tbl = _decSeeds[Crypt1];
                    uint tmp = (address & 0x01FFFFFF) ^ (h1 << 8);
                    uint mask = 0;
                    for (int i = 0; i < TableSizes[Crypt1]; i++)
                        mask |= ((tmp >> i) & 1u) << tbl[i];
                    address = ((mask ^ h2) | command) & DecryptMask;
                    break;
                }
                case 2:
                {
                    var (hi, lo) = Permute(_decSeeds[Crypt2], TableSizes[Crypt2],
                                           (address & 0x01FFFFFF) ^ (h1 << 1), value ^ (h1 << 16));
                    address = ((hi ^ (h2 << 8)) | command) & DecryptMask;
                    value   = lo ^ h2;
                    break;
                }
                case 3:
                {
                    var tbl = _decSeeds[Crypt3];
                    uint tmp = address ^ (h1 << 8);
                    address = ((BytesToHalf(tbl[GetByte(tmp, 1)], tbl[GetByte(tmp, 2)])
                                | (tmp & 0xFFFF0000)) ^ (h2 << 4)) & DecryptMask;
                    break;
                }
                case 4:
                {
                    var tbl = _decSeeds[Crypt3];
                    uint tmp = address ^ (h1 << 8);
                    address = ((BytesToHalf(tbl[GetByte(tmp, 2)], tbl[GetByte(tmp, 1)])
                                | (tmp & 0xFFFF0000)) ^ (h2 << 4)) & DecryptMask;
                    value = Substitute(tbl, value ^ (h1 << 9)) ^ (h2 << 5);
                    break;
                }
                case 7:
                    SeedRefresh(address);
                    break;
            }
            return true;
        }

        /// <summary>Encrypts one line with <paramref name="requestedKey"/> (or the code's own key bits).</summary>
        private void Gs3Encrypt(ref uint address, ref uint value, byte requestedKey)
        {
            uint h1 = _hseeds[1], h2 = _hseeds[2];
            uint command = address & 0xFE000000;
            byte key = requestedKey > 0 && requestedKey < 8 ? requestedKey : (byte)((address >> 25) & 0x7);

            if (_lineTwo)
            {
                _lineTwo = false;
                switch (_xkey)
                {
                    case 1:
                    case 2:
                    {
                        var (hi, lo) = Permute(_encSeeds[CryptX1], TableSizes[CryptX1],
                                               address ^ (h2 << 3), value ^ h2);
                        address = hi ^ (h1 << 2);
                        value   = lo ^ (h1 << 13);
                        break;
                    }
                    case 3:
                    case 4:
                    {
                        var tbl = _encSeeds[Crypt3];
                        address = Substitute(tbl, address ^ (h2 << 16)) ^ (h1 << 3);
                        value   = Substitute(tbl, value ^ (h2 << 5)) ^ (h1 << 9);
                        break;
                    }
                }
                return;
            }

            if (command >= 0x30000000 && command <= 0x6FFFFFFF)
            {
                _lineTwo = true;
                _xkey = key;
            }

            switch (key)
            {
                case 1:
                {
                    var tbl = _encSeeds[Crypt1];
                    uint tmp = (address & 0x01FFFFFF) ^ h2;
                    uint mask = 0;
                    for (int i = 0; i < TableSizes[Crypt1]; i++)
                        mask |= ((tmp >> i) & 1u) << tbl[i];
                    address = (mask ^ (h1 << 8)) | command;
                    break;
                }
                case 2:
                {
                    var (hi, lo) = Permute(_encSeeds[Crypt2], TableSizes[Crypt2],
                                           (address ^ (h2 << 8)) & 0x01FFFFFF, value ^ h2);
                    address = (hi ^ (h1 << 1)) | command;
                    value   = lo ^ (h1 << 16);
                    break;
                }
                case 3:
                {
                    var tbl = _encSeeds[Crypt3];
                    uint tmp = (address & DecryptMask) ^ (h2 << 4);
                    address = (BytesToHalf(tbl[GetByte(tmp, 1)], tbl[GetByte(tmp, 2)])
                               | (tmp & 0xFFFF0000)) ^ (h1 << 8);
                    break;
                }
                case 4:
                {
                    var tbl = _encSeeds[Crypt3];
                    uint tmp = (address & DecryptMask) ^ (h2 << 4);
                    address = (BytesToHalf(tbl[GetByte(tmp, 2)], tbl[GetByte(tmp, 1)])
                               | (tmp & 0xFFFF0000)) ^ (h1 << 8);
                    value = Substitute(tbl, value ^ (h2 << 5)) ^ (h1 << 9);
                    break;
                }
                case 7:
                    SeedRefresh(address);
                    break;
            }
            address |= (uint)key << 25;
        }

        // -----------------------------------------------------------------------
        // Regex
        // -----------------------------------------------------------------------

        private static readonly Regex HexPair =
            new Regex(@"^([0-9A-Fa-f]{8})\s+([0-9A-Fa-f]{8})$", RegexOptions.Compiled);

        // -----------------------------------------------------------------------
        // ICheatCodeConverter
        // -----------------------------------------------------------------------

        /// <inheritdoc/>
        public IReadOnlyList<RawCode> Decode(string input)
        {
            Reset();
            var result = new List<RawCode>();
            foreach (var rawLine in input.Split('\n'))
            {
                var m = HexPair.Match(rawLine.Trim());
                if (!m.Success) continue;

                uint addr = Convert.ToUInt32(m.Groups[1].Value, 16);
                uint val  = Convert.ToUInt32(m.Groups[2].Value, 16);

                if (Gs3Decrypt(ref addr, ref val))
                    result.Add(new RawCode(addr, val));
            }
            return result;
        }

        /// <inheritdoc/>
        /// <remarks>Encrypts every code with <see cref="Key"/>, as Omniconvert does.</remarks>
        public string Encode(IEnumerable<RawCode> codes) => EncodeWithKey(codes, Key);

        /// <summary>
        /// Encodes raw codes with a specific GS3 key (1–7), or 0 to take each code's key from its own
        /// bits 25–27.
        /// </summary>
        public string EncodeWithKey(IEnumerable<RawCode> codes, byte key)
        {
            Reset();
            var sb = new StringBuilder();
            foreach (var code in codes)
            {
                uint addr = code.Address;
                uint val  = code.Value;
                Gs3Encrypt(ref addr, ref val, key);
                sb.Append($"{addr:X8} {val:X8}\n");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
