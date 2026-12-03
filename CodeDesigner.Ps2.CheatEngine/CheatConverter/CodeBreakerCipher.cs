using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace CodeDesigner.Ps2.CheatEngine
{
    /// <summary>
    /// CodeBreaker PS2 code encryption: v1 (versions 1 to 6) and v7 (version 7 and later, keyed by
    /// "beefcodes"), and the cipher state of one game's code list.
    /// <para>
    /// A code list starts raw (unencrypted) or v1-encrypted; a <c>BEEFC0DE</c> (or <c>BEEFC0DF</c>) code
    /// switches it to v7, keyed by the code's value. Lists usually carry that code v1-encrypted:
    /// <c>B4336FA9 4DFEFB79</c> is <c>BEEFC0DE 00000000</c>. A <c>BEEFC0DF</c> also re-encrypts the seed
    /// tables with the code after it.
    /// </para>
    /// <para>
    /// Ported to C# from <c>cb2_crypto.c</c> and <c>cheats_common.c</c> in cb2util
    /// (https://github.com/mlafeldt/cb2util, Copyright © 2006–2013 Mathias Lafeldt, MIT License)
    /// and checked against its test fixtures.
    /// </para>
    /// </summary>
    public sealed class CodeBreakerCipher
    {
        /// <summary>v1: three tables of 16 words, indexed by a code's command nibble.</summary>
        private static readonly uint[,] Cb1Seeds = {
            {
                0x0A0B8D9B,0x0A0133F8,0x0AF733EC,0x0A15C574,
                0x0A50AC20,0x0A920FB9,0x0A599F0B,0x0A4AA0E3,
                0x0A21C012,0x0A906254,0x0A31FD54,0x0A091C0E,
                0x0A372B38,0x0A6F266C,0x0A61DD4A,0x0A0DBF92,
            },
            {
                0x00288596,0x0037DD28,0x003BEEF1,0x000BC822,
                0x00BC935D,0x00A139F2,0x00E9BBF8,0x00F57F7B,
                0x0090D704,0x001814D4,0x00C5848E,0x005B83E7,
                0x00108CF7,0x0046CE5A,0x003A5BF4,0x006FAFFC,
            },
            {
                0x1DD9A10A,0xB95AB9B0,0x5CF5D328,0x95FE7F10,
                0x8E2D6303,0x16BB6286,0xE389324C,0x07AC6EA8,
                0xAA4811D8,0x76CE4E18,0xFE447516,0xF9CD94D0,
                0x4C24DEDB,0x68275C4E,0x72494382,0xC8AA88E8,
            },
        };


        /// <summary>v7: the default seed tables, five of 256 bytes.</summary>
        private static readonly byte[][] DefSeeds = {
            new byte[] {
                0x84,0x01,0x21,0xA4,0xFA,0x4D,0x50,0x8D,0x75,0x33,0xC5,0xF7,0x4A,0x6D,0x7C,0xA6,
                0x1C,0xF8,0x40,0x18,0xA1,0xB3,0xA2,0xF9,0x6A,0x19,0x63,0x66,0x29,0xAE,0x10,0x75,
                0x84,0x7D,0xEC,0x6A,0xF9,0x2D,0x8E,0x33,0x44,0x5C,0x33,0x6D,0x78,0x3E,0x1B,0x6C,
                0x02,0xE0,0x7D,0x77,0x1D,0xB1,0x61,0x2A,0xCD,0xC1,0x38,0x53,0x1F,0xA1,0x6E,0x3D,
                0x03,0x0D,0x05,0xDC,0x50,0x19,0x85,0x89,0x9B,0xF1,0x8A,0xC2,0xD1,0x5C,0x22,0xC4,
                0x11,0x29,0xF6,0x13,0xEC,0x06,0xE4,0xBD,0x08,0x9E,0xB7,0x8D,0x72,0x92,0x10,0x3C,
                0x41,0x4E,0x81,0x55,0x08,0x9C,0xA3,0xBC,0xA1,0x79,0xB0,0x7A,0x94,0x3A,0x39,0x95,
                0x7A,0xC6,0x96,0x21,0xB0,0x07,0x17,0x5E,0x53,0x54,0x08,0xCF,0x85,0x6C,0x4B,0xBE,
                0x30,0x82,0xDD,0x1D,0x3A,0x24,0x3C,0xB2,0x67,0x0C,0x36,0x03,0x51,0x60,0x3F,0x67,
                0xF1,0xB2,0x77,0xDC,0x12,0x9D,0x7B,0xCE,0x65,0xF8,0x75,0xEA,0x23,0x63,0x99,0x54,
                0x37,0xC0,0x3C,0x42,0x77,0x12,0xB7,0xCA,0x54,0xF1,0x26,0x1D,0x1E,0xD1,0xAB,0x2C,
                0xAF,0xB6,0x91,0x2E,0xBD,0x84,0x0B,0xF2,0x1A,0x1E,0x26,0x1E,0x00,0x12,0xB7,0x77,
                0xD6,0x61,0x1C,0xCE,0xA9,0x10,0x19,0xAA,0x88,0xE6,0x35,0x29,0x32,0x5F,0x57,0xA7,
                0x94,0x93,0xA1,0x2B,0xEB,0x9B,0x17,0x2A,0xAA,0x60,0xD5,0x19,0xB2,0x4E,0x5A,0xE2,
                0xC9,0x4A,0x00,0x68,0x6E,0x59,0x36,0xA6,0xA0,0xF9,0x19,0xA2,0xC7,0xC9,0xD4,0x29,
                0x5C,0x99,0x3C,0x5C,0xE2,0xCB,0x94,0x40,0x8B,0xF4,0x3B,0xD2,0x38,0x7D,0xBF,0xD0,
            },
            new byte[] {
                0xCC,0x6D,0x5D,0x0B,0x70,0x25,0x5D,0x68,0xFE,0xBE,0x6C,0x3F,0xA4,0xD9,0x95,0x5F,
                0x30,0xAE,0x34,0x39,0x00,0x89,0xDC,0x5A,0xC8,0x82,0x24,0x3A,0xFC,0xDA,0x3C,0x1F,
                0x73,0x3F,0x63,0xAA,0x53,0xBD,0x4E,0xB5,0x33,0x48,0x59,0xC1,0xB7,0xE0,0x0C,0x99,
                0xEC,0x3B,0x32,0x26,0xB3,0xB1,0xE2,0x8E,0x54,0x41,0x55,0xDB,0x1D,0x90,0x0B,0x48,
                0xF3,0x3F,0xCA,0x1F,0x19,0xEB,0x7F,0x56,0x52,0xD7,0x20,0x67,0x59,0x4F,0x4E,0xDC,
                0xBB,0x6A,0x8E,0x45,0x88,0x0B,0x93,0xAC,0xCD,0x0E,0x29,0x18,0x7A,0x16,0x8D,0x8D,
                0xC2,0x88,0x6A,0x9D,0x39,0xF4,0x93,0x14,0xCD,0xE0,0x6B,0xC7,0x28,0x21,0x5C,0x97,
                0x70,0x7C,0xAB,0x53,0x46,0x33,0x03,0x18,0xDF,0x91,0xFE,0x06,0xC0,0xFF,0xA2,0x58,
                0xF3,0xB0,0x6B,0x9B,0x71,0x91,0x23,0xDA,0x92,0x67,0x14,0x34,0x9F,0xA5,0xAF,0x65,
                0x62,0xE8,0x7F,0x79,0x35,0x32,0x29,0x3E,0x4F,0xDC,0xC7,0x8E,0xF1,0x21,0x9D,0x3B,
                0x61,0xFC,0x0B,0x02,0xEC,0xE4,0xA7,0xEA,0x77,0xE7,0x21,0x63,0x97,0x7F,0x23,0x8A,
                0x8B,0xBE,0x4E,0x90,0xC0,0x89,0x04,0x44,0x90,0x57,0x41,0xB5,0x74,0xAD,0xB1,0xE9,
                0xF3,0x91,0xC7,0x27,0x3E,0x00,0x81,0x99,0xEE,0x38,0xF5,0x32,0x4F,0x27,0x4F,0x64,
                0x39,0x3D,0xD3,0x0B,0x99,0xD5,0x99,0xD6,0x10,0x4B,0x43,0x17,0x38,0x34,0x54,0x63,
                0x19,0x36,0xBD,0x15,0xB1,0x06,0x1E,0xDE,0x1B,0xAF,0xEB,0xFA,0x56,0xB8,0x8D,0x9D,
                0x14,0x1A,0xA6,0x49,0x56,0x19,0xCA,0xC1,0x40,0x6D,0x71,0xDE,0x68,0xC1,0xC3,0x4A,
            },
            new byte[] {
                0x69,0x31,0x5C,0xAB,0x7F,0x5B,0xE9,0x81,0x32,0x58,0x32,0x0A,0x97,0xF3,0xC7,0xCF,
                0xBB,0x1D,0xCF,0x0E,0x83,0x35,0x4C,0x58,0xCE,0xF7,0x8A,0xE4,0xB0,0xE4,0x83,0x48,
                0x81,0x77,0x7C,0x3F,0xBC,0x27,0x3A,0x1B,0xA4,0xE9,0x06,0xA4,0x15,0xAB,0x90,0x10,
                0x7D,0x74,0xDA,0xFC,0x36,0x09,0xCC,0xF7,0x12,0xB6,0xF4,0x94,0xE9,0x8B,0x6A,0x3B,
                0x5E,0x71,0x46,0x3E,0x0B,0x78,0xAD,0x3B,0x94,0x5B,0x89,0x85,0xA3,0xE0,0x01,0xEB,
                0x84,0x41,0xAA,0xD7,0xB3,0x17,0x16,0xC3,0x6C,0xB1,0x81,0x73,0xEC,0xE4,0x6E,0x09,
                0x56,0xEE,0x7A,0xF6,0x75,0x6A,0x73,0x95,0x8D,0xDA,0x51,0x63,0x8B,0xBB,0xE0,0x4D,
                0xF8,0xA0,0x27,0xF2,0x9F,0xC8,0x15,0x5A,0x23,0x85,0x58,0x04,0x4A,0x57,0x28,0x20,
                0x6D,0x9D,0x85,0x83,0x3C,0xBF,0x02,0xB0,0x96,0xE8,0x73,0x6F,0x20,0x6E,0xB0,0xE4,
                0xC6,0xFA,0x71,0xA6,0x5D,0xC5,0xA0,0xA3,0xF8,0x5C,0x99,0xCB,0x9C,0x04,0x3A,0xB2,
                0x04,0x8D,0xA2,0x9D,0x32,0xF0,0xBD,0xAA,0xEA,0x81,0x79,0xE2,0xA1,0xBA,0x89,0x12,
                0xD5,0x9F,0x81,0xEB,0x63,0xE7,0xE5,0xD4,0xE9,0x0E,0x30,0xBC,0xCB,0x70,0xDD,0x51,
                0x77,0xC0,0x80,0xB3,0x49,0x03,0x9A,0xB8,0x8C,0xA7,0x63,0x62,0x8F,0x72,0x5C,0xA6,
                0xA0,0xCF,0x4F,0xB4,0x86,0xFD,0x49,0xFA,0x4A,0x85,0xDB,0xFE,0x61,0xB7,0x3A,0xD7,
                0x83,0x70,0x57,0x49,0x83,0xA7,0x10,0x73,0x74,0x37,0x87,0xFD,0x6B,0x28,0xB7,0x31,
                0x1E,0x54,0x1C,0xE9,0xD0,0xB1,0xCA,0x76,0x3B,0x21,0xF7,0x67,0xBB,0x48,0x69,0x39,
            },
            new byte[] {
                0x8D,0xD1,0x8C,0x7B,0x83,0x8C,0xA8,0x18,0xA7,0x4A,0x14,0x03,0x88,0xB3,0xCE,0x74,
                0xBF,0x5B,0x87,0x67,0xA7,0x85,0x6B,0x62,0x96,0x7C,0xA9,0xA6,0xF6,0x9E,0xF4,0x73,
                0xC5,0xC4,0xB0,0x2B,0x73,0x2E,0x36,0x77,0xDF,0xBA,0x57,0xFF,0x7F,0xE9,0x84,0xE1,
                0x8D,0x7B,0xA2,0xEF,0x4F,0x10,0xF3,0xD3,0xE8,0xB4,0xBA,0x20,0x28,0x79,0x18,0xD6,
                0x0F,0x1C,0xAA,0xBD,0x0E,0x45,0xF7,0x6C,0x68,0xB9,0x29,0x40,0x1A,0xCF,0xB6,0x0A,
                0x13,0xF8,0xC0,0x9C,0x87,0x10,0x36,0x14,0x73,0xA1,0x75,0x27,0x14,0x55,0xAF,0x78,
                0x9A,0x08,0xC9,0x05,0xF2,0xEC,0x24,0x1B,0x07,0x4A,0xDC,0xF6,0x48,0xC6,0x25,0xCD,
                0x12,0x1D,0xAF,0x51,0x8F,0xE9,0xCA,0x2C,0x80,0x57,0x78,0xB7,0x96,0x07,0x19,0x77,
                0x6E,0x16,0x45,0x47,0x8E,0x9C,0x18,0x55,0xF1,0x72,0xB3,0x8A,0xEA,0x4E,0x8D,0x90,
                0x2E,0xBC,0x08,0xAC,0xF6,0xA0,0x5C,0x16,0xE3,0x7A,0xEE,0x67,0xB8,0x58,0xDC,0x16,
                0x40,0xED,0xF9,0x18,0xB3,0x0E,0xD8,0xEE,0xE1,0xFA,0xC3,0x9F,0x82,0x99,0x32,0x41,
                0x34,0xBE,0xC9,0x50,0x36,0xE5,0x66,0xAA,0x0D,0x43,0xF0,0x3F,0x26,0x7C,0xF3,0x87,
                0x26,0xA4,0xF5,0xF8,0xA0,0x32,0x46,0x74,0x2E,0x5A,0xE2,0xE7,0x6B,0x02,0xA8,0xD0,
                0xCF,0xB8,0x33,0x15,0x3B,0x4F,0xC7,0x7A,0xE8,0x3D,0x75,0xD2,0xFE,0x42,0x22,0x22,
                0xA8,0x21,0x33,0xFB,0xB0,0x87,0x92,0x99,0xCA,0xD7,0xD7,0x88,0xAC,0xE4,0x75,0x83,
                0x56,0xBF,0xCE,0xED,0x4F,0xF6,0x22,0x07,0xCA,0xBC,0xD2,0xEF,0x1B,0x75,0xD6,0x2D,
            },
            new byte[] {
                0xD2,0x4F,0x76,0x51,0xEB,0xA1,0xAD,0x84,0xD6,0x19,0xE6,0x97,0xD9,0xD3,0x58,0x6B,
                0xFB,0xB8,0x20,0xFD,0x49,0x56,0x1B,0x50,0x61,0x10,0x57,0xB8,0x78,0x07,0xC1,0x4A,
                0xA2,0xEA,0x47,0x80,0x00,0x4A,0xB3,0x4E,0x6F,0x1A,0xC1,0xD5,0x22,0xF8,0x54,0x2F,
                0x33,0xE5,0x7F,0xB4,0x13,0x02,0xA3,0xA1,0x8B,0x1C,0x6F,0x19,0xD6,0x42,0xB3,0x24,
                0x4B,0x04,0x30,0x10,0x02,0x23,0x6F,0x10,0x03,0x4B,0x0E,0x33,0x55,0x22,0xA4,0x78,
                0xEC,0xD2,0x4A,0x11,0x8B,0xFC,0xFF,0x14,0x7A,0xED,0x06,0x47,0x86,0xFC,0xF0,0x03,
                0x0F,0x75,0x07,0xE4,0x9A,0xD3,0xBB,0x0D,0x97,0x1F,0x6F,0x80,0x62,0xA6,0x9E,0xC6,
                0xB1,0x10,0x81,0xA1,0x6D,0x55,0x0F,0x9E,0x1B,0xB7,0xF5,0xDC,0x62,0xA8,0x63,0x58,
                0xCF,0x2F,0x6A,0xAD,0x5E,0xD3,0x3F,0xBD,0x8D,0x9B,0x2A,0x8B,0xDF,0x60,0xB9,0xAF,
                0xAA,0x70,0xB4,0xA8,0x17,0x99,0x72,0xB9,0x88,0x9D,0x3D,0x2A,0x11,0x87,0x1E,0xF3,
                0x9D,0x33,0x8D,0xED,0x52,0x60,0x36,0x71,0xFF,0x7B,0x37,0x84,0x3D,0x27,0x9E,0xD9,
                0xDF,0x58,0xF7,0xC2,0x58,0x0C,0x9D,0x5E,0xEE,0x23,0x83,0x70,0x3F,0x95,0xBC,0xF5,
                0x42,0x86,0x91,0x5B,0x3F,0x77,0x31,0xD2,0xB7,0x09,0x59,0x53,0xF5,0xF2,0xE5,0xF1,
                0xDC,0x92,0x83,0x14,0xC1,0xA2,0x25,0x62,0x13,0xFD,0xD4,0xC5,0x54,0x9D,0x9C,0x27,
                0x6C,0xC2,0x75,0x8B,0xBC,0xC7,0x4E,0x0A,0xF6,0x5C,0x2F,0x12,0x8E,0x25,0xBB,0xF2,
                0x5F,0x89,0xAA,0xEA,0xD9,0xCD,0x05,0x74,0x20,0xD6,0x17,0xED,0xF0,0x66,0x6C,0x7B,
            },
        };

        /// <summary>v7: the default key.</summary>
        private static readonly uint[] DefKey = { 0xD0DBA9D7, 0x13A0A96C, 0x80410DF0, 0x2CCDBE1F, 0xE570A86B };

        private static readonly BigInteger RsaModulus = new BigInteger(18446744073709551605UL); // 0xFFFFFFFFFFFFFFF5
        private static readonly BigInteger RsaDecKey = new BigInteger(11UL);
        private static readonly BigInteger RsaEncKey = new BigInteger(2682110966135737091UL);

        /// <summary>The address word of a beefcode (<c>BEEFC0DF</c> is the reseeding variant).</summary>
        public const uint BeefCode = 0xBEEFC0DE;

        /// <summary>True for <c>BEEFC0DE</c> and <c>BEEFC0DF</c>.</summary>
        public static bool IsBeefcode(uint addr) => (addr & 0xFFFFFFFE) == BeefCode;

        // -----------------------------------------------------------------------
        // v1
        // -----------------------------------------------------------------------

        /// <summary>Encrypts one code with the v1 cipher (CodeBreaker 1 to 6).</summary>
        public static (uint Addr, uint Val) Cb1Encrypt(uint addr, uint val)
        {
            int cmd = (int)(addr >> 28);
            uint a = ((addr & 0xFF) << 16) | ((addr >> 8) & 0xFFFF);
            a = ((addr & 0xFF000000) | ((a + Cb1Seeds[1, cmd]) & 0x00FFFFFF)) ^ Cb1Seeds[0, cmd];
            uint v = cmd > 2 ? a ^ (val + Cb1Seeds[2, cmd]) : val;
            return (a, v);
        }

        /// <summary>Decrypts one code with the v1 cipher (CodeBreaker 1 to 6).</summary>
        public static (uint Addr, uint Val) Cb1Decrypt(uint addr, uint val)
        {
            int cmd = (int)(addr >> 28);
            uint v = cmd > 2 ? (addr ^ val) - Cb1Seeds[2, cmd] : val;
            uint tmp = addr ^ Cb1Seeds[0, cmd];
            uint a = tmp - Cb1Seeds[1, cmd];
            return ((tmp & 0xFF000000) | ((a & 0xFFFF) << 8) | ((a >> 16) & 0xFF), v);
        }

        // -----------------------------------------------------------------------
        // v7 building blocks
        // -----------------------------------------------------------------------

        /// <summary>ARCFOUR (RC4): a key schedule, then a keystream XORed over the data.</summary>
        private sealed class Arc4
        {
            private readonly byte[] _s = new byte[256];
            private int _i, _j;

            public Arc4(ReadOnlySpan<byte> key)
            {
                for (int n = 0; n < 256; n++) _s[n] = (byte)n;
                for (int n = 0, j = 0; n < 256; n++)
                {
                    j = (j + _s[n] + key[n % key.Length]) & 0xFF;
                    (_s[n], _s[j]) = (_s[j], _s[n]);
                }
            }

            public void Crypt(Span<byte> data)
            {
                for (int n = 0; n < data.Length; n++)
                {
                    _i = (_i + 1) & 0xFF;
                    _j = (_j + _s[_i]) & 0xFF;
                    (_s[_i], _s[_j]) = (_s[_j], _s[_i]);
                    data[n] ^= _s[(_s[_i] + _s[_j]) & 0xFF];
                }
            }
        }

        /// <summary>The inverse of an odd <paramref name="x"/> modulo 2³² (Newton's method).</summary>
        public static uint ModInverse(uint x)
        {
            uint y = x;
            for (int k = 0; k < 4; k++) y *= 2 - y * x;
            return y;
        }

        /// <summary>The code as one 64-bit number raised to <paramref name="key"/>, when it is below the modulus.</summary>
        private static (uint, uint) Rsa(uint addr, uint val, BigInteger key)
        {
            var code = new BigInteger(((ulong)addr << 32) | val);
            if (code >= RsaModulus) return (addr, val);
            ulong r = (ulong)BigInteger.ModPow(code, key, RsaModulus);
            return ((uint)(r >> 32), (uint)r);
        }

        private static byte[] WordsToBytes(ReadOnlySpan<uint> words)
        {
            var bytes = new byte[words.Length * 4];
            for (int i = 0; i < words.Length; i++)
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), words[i]);
            return bytes;
        }

        private static uint LeWord(ReadOnlySpan<byte> bytes, int index) =>
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(index * 4));

        // -----------------------------------------------------------------------
        // A code list's cipher state (cb2util's globals, reset per game)
        // -----------------------------------------------------------------------

        private enum Mode { Raw, V1, V7 }

        private byte[] _seeds = new byte[5 * 256];
        private readonly uint[] _key = new uint[5];
        private Mode _mode = Mode.Raw;
        private bool _v7Init;
        private bool _beefcodf;
        private int _lines;

        /// <summary>How many lines a code of this command takes (multi-line codes keep their mode).</summary>
        private static int CodeLines(uint addr)
        {
            uint cmd = addr >> 28;
            if (cmd < 3 || cmd > 6) return 1;
            if (cmd == 3) return (addr & 0x00400000) != 0 ? 2 : 1;
            return 2;
        }

        private uint SeedWord(int table, int i) => LeWord(_seeds.AsSpan(table * 256, 256), i);

        private void KeyFromSeeds(uint val)
        {
            byte p0 = (byte)val, p1 = (byte)(val >> 8), p2 = (byte)(val >> 16), p3 = (byte)(val >> 24);
            byte S(int t, byte i) => _seeds[t * 256 + i];
            _key[0] = (uint)((S(3, p3) << 24) | (S(2, p2) << 16) | (S(1, p1) << 8) | S(0, p0));
            _key[1] = (uint)((S(0, p3) << 24) | (S(3, p2) << 16) | (S(2, p1) << 8) | S(1, p0));
            _key[2] = (uint)((S(1, p3) << 24) | (S(0, p2) << 16) | (S(3, p1) << 8) | S(2, p0));
            _key[3] = (uint)((S(2, p3) << 24) | (S(1, p2) << 16) | (S(0, p1) << 8) | S(3, p0));
        }

        /// <summary>A beefcode's value sets up (<paramref name="init"/>) or changes the key and seeds.</summary>
        private void Beefcode(bool init, uint val)
        {
            if (init)
            {
                _beefcodf = false;
                Array.Copy(DefKey, _key, 5);
                if (val != 0)
                {
                    _seeds = new byte[5 * 256];
                    for (int t = 0; t < 5; t++) Array.Copy(DefSeeds[t], 0, _seeds, t * 256, 256);
                    KeyFromSeeds(val);
                }
                else
                {
                    Array.Clear(_seeds);
                }
            }
            else if (val != 0)
            {
                KeyFromSeeds(val);
            }
            else
            {
                Array.Clear(_seeds);
                Array.Clear(_key, 0, 4);
            }

            // The key encrypts each seed table, and itself for the next.
            for (int t = 0; t < 5; t++)
            {
                byte[] keyBytes = WordsToBytes(_key);
                var rc4 = new Arc4(keyBytes);
                rc4.Crypt(_seeds.AsSpan(t * 256, 256));
                rc4.Crypt(keyBytes);
                for (int k = 0; k < 5; k++) _key[k] = LeWord(keyBytes, k);
            }
        }

        private (uint, uint) Rc4Code(uint addr, uint val)
        {
            byte[] code = WordsToBytes(new[] { addr, val });
            new Arc4(WordsToBytes(_key)).Crypt(code);
            return (LeWord(code, 0), LeWord(code, 1));
        }

        /// <summary>After a <c>BEEFC0DF</c>, the next code's (decrypted) words re-encrypt the seeds.</summary>
        private void Reseed(uint addr, uint val)
        {
            new Arc4(WordsToBytes(new[] { addr, val })).Crypt(_seeds);
            _beefcodf = false;
        }

        private uint AddrMultiplier => (_key[0] - _key[1]) | 1;
        private uint ValMultiplier => (_key[2] + _key[3]) | 1;

        private (uint, uint) Cb7Encrypt(uint addr, uint val)
        {
            uint a = addr * AddrMultiplier;
            uint v = val * ValMultiplier;
            (a, v) = Rc4Code(a, v);
            (a, v) = Rsa(a, v, RsaEncKey);
            for (int i = 0; i <= 63; i++)
            {
                a = ((a + SeedWord(2, i)) ^ SeedWord(0, i)) - (v ^ SeedWord(4, i));
                v = ((v - SeedWord(3, i)) ^ SeedWord(1, i)) + (a ^ SeedWord(4, i));
            }
            if (IsBeefcode(addr)) Beefcode(false, val);
            else if (_beefcodf) Reseed(addr, val);
            return (a, v);
        }

        private (uint, uint) Cb7Decrypt(uint addr, uint val)
        {
            uint a = addr, v = val;
            for (int i = 63; i >= 0; i--)
            {
                v = ((v - (a ^ SeedWord(4, i))) ^ SeedWord(1, i)) + SeedWord(3, i);
                a = ((a + (v ^ SeedWord(4, i))) ^ SeedWord(0, i)) - SeedWord(2, i);
            }
            (a, v) = Rsa(a, v, RsaDecKey);
            (a, v) = Rc4Code(a, v);
            a *= ModInverse(AddrMultiplier);
            v *= ModInverse(ValMultiplier);
            if (_beefcodf) Reseed(a, v);
            else if (IsBeefcode(a)) Beefcode(false, v);
            return (a, v);
        }

        /// <summary>A beefcode turns v7 on (keyed by its value); <c>BEEFC0DF</c> also reseeds with the next code.</summary>
        private void SawBeefcode(uint addr, uint val)
        {
            Beefcode(!_v7Init, val);
            _v7Init = true;
            _mode = Mode.V7;
            _beefcodf = (addr & 1) == 1;
        }

        /// <summary>Encrypts the next code of a list (v1 until a beefcode, v7 after).</summary>
        public (uint Addr, uint Val) Encrypt(uint addr, uint val)
        {
            var result = _mode == Mode.V7 ? Cb7Encrypt(addr, val) : Cb1Encrypt(addr, val);
            if (IsBeefcode(addr)) SawBeefcode(addr, val);
            return result;
        }

        /// <summary>
        /// Decrypts the next code of a list, telling raw from v1 codes as it goes (cb2util's
        /// <c>cb_decrypt_code2</c>).
        /// </summary>
        public (uint Addr, uint Val) Decrypt(uint addr, uint val)
        {
            uint a = addr, v = val;
            if (_mode != Mode.V7)
            {
                if (_lines == 0)
                {
                    if (((a >> 24) & 0x0E) != 0)
                    {
                        if (IsBeefcode(a)) return (a, v); // a raw beefcode is left alone
                        _mode = Mode.V1;
                        (a, v) = Cb1Decrypt(a, v);
                    }
                    else
                    {
                        _mode = Mode.Raw;
                    }
                    _lines = CodeLines(a) - 1;
                }
                else
                {
                    _lines--;
                    if (_mode == Mode.Raw) return (a, v);
                    (a, v) = Cb1Decrypt(a, v);
                }
            }
            else
            {
                (a, v) = Cb7Decrypt(a, v);
                if (_lines == 0)
                {
                    _lines = CodeLines(a);
                    if (_lines == 1 && a == 0xFFFFFFFF)
                    {
                        _lines = 0;
                        return (a, v);
                    }
                }
                _lines--;
            }
            if (IsBeefcode(a))
            {
                SawBeefcode(a, v);
                _lines = 1;
            }
            return (a, v);
        }

        // -----------------------------------------------------------------------
        // Code lists as text
        // -----------------------------------------------------------------------

        private static readonly Regex CodeLine =
            new Regex(@"^\s*([0-9A-Fa-f]{8})\s+([0-9A-Fa-f]{8})\s*$", RegexOptions.Compiled);

        private static readonly Regex TitleLine = new Regex("^\\s*\".*\"\\s*$", RegexOptions.Compiled);

        private static bool TryParse(string line, out uint addr, out uint val)
        {
            var m = CodeLine.Match(line);
            addr = val = 0;
            if (!m.Success) return false;
            addr = Convert.ToUInt32(m.Groups[1].Value, 16);
            val = Convert.ToUInt32(m.Groups[2].Value, 16);
            return true;
        }

        private static IEnumerable<string> Lines(string text) => text.Replace("\r\n", "\n").Split('\n');

        /// <summary>
        /// Decrypts a code list (raw, v1 or v7, mixed), keeping titles and descriptions. Each <c>"Game title"</c>
        /// line starts afresh; beefcodes and the lines that only key the cipher are left out, as cb2util prints them.
        /// </summary>
        public static string DecryptList(string text)
        {
            var cb = new CodeBreakerCipher();
            bool beefcodf = false;
            int fixBeef = 0;
            var output = new List<string>();
            foreach (string line in Lines(text))
            {
                if (TitleLine.IsMatch(line))
                {
                    cb = new CodeBreakerCipher();
                    beefcodf = false;
                    fixBeef = 0;
                    output.Add(line);
                    continue;
                }
                if (!TryParse(line, out uint addr, out uint val))
                {
                    output.Add(line);
                    continue;
                }
                var (a, v) = cb.Decrypt(addr, val);
                if (beefcodf)
                {
                    beefcodf = false;
                    continue;
                }
                if (fixBeef > 0)
                {
                    if (a == 0x000FFFFE || a == 0x000FFFFF)
                    {
                        fixBeef--;
                        continue;
                    }
                    fixBeef = 0;
                }
                if (IsBeefcode(a))
                {
                    beefcodf = (a & 1) == 1;
                    fixBeef = 2;
                    continue;
                }
                output.Add($"{a:X8} {v:X8}");
            }
            return string.Join("\n", output);
        }

        /// <summary>
        /// Encrypts a raw code list. v7 puts the common key (<c>BEEFC0DE 00000000</c>, written
        /// <c>B4336FA9 4DFEFB79</c>) before each game's first code; v1 encrypts each code alone. Beefcodes
        /// already in the list are kept and take effect.
        /// </summary>
        public static string EncryptList(string text, bool v7)
        {
            var cb = new CodeBreakerCipher();
            bool keyed = false;
            var output = new List<string>();
            foreach (string line in Lines(text))
            {
                if (TitleLine.IsMatch(line))
                {
                    cb = new CodeBreakerCipher();
                    keyed = false;
                    output.Add(line);
                    continue;
                }
                if (!TryParse(line, out uint addr, out uint val))
                {
                    output.Add(line);
                    continue;
                }
                if (v7 && !keyed && !IsBeefcode(addr))
                {
                    var (ka, kv) = cb.Encrypt(BeefCode, 0);
                    output.Add($"{ka:X8} {kv:X8}");
                }
                keyed = true;
                var (ea, ev) = cb.Encrypt(addr, val);
                output.Add($"{ea:X8} {ev:X8}");
            }
            return string.Join("\n", output);
        }

        /// <summary>The codes of a (decrypted) list, skipping every other line.</summary>
        internal static List<RawCode> ParseCodes(string text)
        {
            var codes = new List<RawCode>();
            foreach (string line in Lines(text))
                if (TryParse(line, out uint addr, out uint val)) codes.Add(new RawCode(addr, val));
            return codes;
        }

        /// <summary>Codes as a list of <c>AAAAAAAA VVVVVVVV</c> lines.</summary>
        internal static string FormatCodes(IEnumerable<RawCode> codes)
        {
            var sb = new StringBuilder();
            foreach (var code in codes) sb.Append(code.ToString()).Append('\n');
            return sb.ToString();
        }

        /// <summary>
        /// How a list looks: v7 (has a beefcode, raw or v1-encrypted), v1 (encrypted command bytes) or raw;
        /// null when it holds no codes.
        /// </summary>
        public static CheatFormat? Detect(string text)
        {
            var codes = ParseCodes(text);
            if (codes.Count == 0) return null;
            bool v1 = false;
            foreach (var c in codes)
            {
                if (IsBeefcode(c.Address) || IsBeefcode(Cb1Decrypt(c.Address, c.Value).Addr))
                    return CheatFormat.CodeBreakerV7;
                if (((c.Address >> 24) & 0x0E) != 0) v1 = true;
            }
            return v1 ? CheatFormat.CodeBreakerV1 : CheatFormat.Raw;
        }
    }
}
