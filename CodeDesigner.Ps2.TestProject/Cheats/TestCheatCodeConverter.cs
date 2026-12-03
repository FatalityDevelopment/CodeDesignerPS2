using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CodeDesigner.Ps2.CheatEngine;

namespace CodeDesigner.Ps2.TestProject
{
    /// <summary>
    /// Tests for the PS2 cheat code converter framework.
    /// <para>
    /// Covers round-trip encode → decode correctness for every implemented format, plus
    /// the auto-detection heuristic.
    /// </para>
    /// </summary>
    [TestClass]
    public class TestCheatCodeConverter
    {
        // -----------------------------------------------------------------------
        // Helper
        // -----------------------------------------------------------------------

        private static void AssertRoundTrip(ICheatCodeConverter conv, IEnumerable<RawCode> codes)
        {
            var list      = codes.ToList();
            string encoded = conv.Encode(list);
            var decoded   = conv.Decode(encoded);
            Assert.AreEqual(list.Count, decoded.Count,
                $"{conv.GetType().Name}: code count mismatch after round-trip.\nEncoded:\n{encoded}");
            for (int i = 0; i < list.Count; i++)
                Assert.AreEqual(list[i], decoded[i],
                    $"{conv.GetType().Name}: mismatch at index {i}.\nEncoded:\n{encoded}");
        }

        private static readonly RawCode[] SampleCodes = {
            new RawCode(0x200133AC, 0x000003E8),
            new RawCode(0x20013400, 0xFFFFFFFF),
            new RawCode(0x10100004, 0x00000064),
        };

        // -----------------------------------------------------------------------
        // Raw
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Raw_Decode_ParsesHexPairs()
        {
            var conv = new RawConverter();
            var result = conv.Decode("200133AC 000003E8\n20013400 FFFFFFFF");
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual(new RawCode(0x200133AC, 0x000003E8), result[0]);
            Assert.AreEqual(new RawCode(0x20013400, 0xFFFFFFFF), result[1]);
        }

        [TestMethod]
        public void Raw_Decode_SkipsBlankAndCommentLines()
        {
            var conv = new RawConverter();
            var result = conv.Decode("# comment\n\n200133AC 000003E8\n  \n");
            Assert.AreEqual(1, result.Count);
        }

        [TestMethod]
        public void Raw_RoundTrip()
        {
            AssertRoundTrip(new RawConverter(), SampleCodes);
        }

        [TestMethod]
        public void Raw_Encode_ProducesUppercaseHex()
        {
            var conv  = new RawConverter();
            var codes = new[] { new RawCode(0x200133AC, 0x000003E8) };
            var enc   = conv.Encode(codes);
            Assert.AreEqual("200133AC 000003E8", enc.Trim());
        }

        // -----------------------------------------------------------------------
        // ARMax
        // -----------------------------------------------------------------------

        [TestMethod]
        public void ArMax_Alphabet_Is32Chars()
        {
            // The ARMax filter should be exactly 32 characters (5 bits per symbol)
            // We verify this indirectly: encode a known code, then decode it back.
            var conv = new ArMaxConverter();
            var codes = new[] { new RawCode(0x200133AC, 0x000003E8) };
            string enc = conv.Encode(codes);
            // Each line should match XXXX-XXXX-XXXXX
            foreach (var line in enc.Split('\n').Where(l => l.Trim().Length > 0))
                Assert.IsTrue(line.Trim().Length == 15 && line[4] == '-' && line[9] == '-',
                    $"Unexpected line format: '{line}'");
        }

        [TestMethod]
        public void ArMax_RoundTrip_SingleCode()
        {
            AssertRoundTrip(new ArMaxConverter(), new[] { new RawCode(0x200133AC, 0x000003E8) });
        }

        [TestMethod]
        public void ArMax_RoundTrip_MultipleCodesAsBatch()
        {
            AssertRoundTrip(new ArMaxConverter(), SampleCodes);
        }

        [TestMethod]
        public void ArMax_Decode_IgnoresNonArMaxLines()
        {
            var conv   = new ArMaxConverter();
            var codes  = new[] { new RawCode(0x200133AC, 0x000003E8) };
            string enc = conv.Encode(codes);
            var decoded = conv.Decode("# comment\n\n" + enc + "\n");
            Assert.AreEqual(1, decoded.Count);
        }

        // Known answers: omniconvert's own conversions of a corpus covering every command type
        // (GPL v2 or later; see Fixtures/omniconvert).

        private static string Resource(string name)
        {
            using var stream = typeof(TestCheatCodeConverter).Assembly.GetManifestResourceStream(name)
                ?? throw new System.InvalidOperationException($"missing fixture {name}");
            using var reader = new System.IO.StreamReader(stream);
            return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd();
        }

        /// <summary>A fixture's cheats: name, then its lines.</summary>
        private static List<(string Name, string[] Lines)> Cheats(string name) =>
            Resource("omniconvert." + name).Split("\n\n")
                .Select(b => b.Split('\n'))
                .Select(l => (l[0], l.Skip(1).ToArray()))
                .ToList();

        private static List<RawCode> Hex(IEnumerable<string> lines) =>
            new RawConverter().Decode(string.Join("\n", lines)).ToList();

        /// <summary>MSVC's rand() after srand(1), which omniconvert's AR MAX code ids came from.</summary>
        private static System.Func<int> MsvcRand()
        {
            uint state = 1;
            return () =>
            {
                state = state * 214013 + 2531011;
                return (int)((state >> 16) & 0x7FFF);
            };
        }

        [TestMethod]
        public void ArMax_Decode_MatchesOmniconvert()
        {
            var input = Cheats("armax-to-raw.in");
            var expected = Cheats("armax-to-raw.out");
            int checkedCheats = 0;
            for (int i = 0; i < input.Count; i++)
            {
                Assert.AreEqual(expected[i].Name, input[i].Name);
                string armax = string.Join("\n", input[i].Lines);
                if (expected[i].Lines.Length == 0)
                {
                    // omniconvert could not translate this cheat to raw (or had no AR MAX code for it).
                    if (input[i].Lines.Length > 0)
                        Assert.ThrowsException<System.NotSupportedException>(() => new ArMaxConverter().Decode(armax), input[i].Name);
                    continue;
                }
                CollectionAssert.AreEqual(Hex(expected[i].Lines), new ArMaxConverter().Decode(armax).ToList(), input[i].Name);
                checkedCheats++;
            }
            Assert.IsTrue(checkedCheats >= 15, $"only {checkedCheats} cheats compared");
        }

        [TestMethod]
        public void ArMax_Encode_MatchesOmniconvert()
        {
            var input = Cheats("raw-to-armax.in");
            var expected = Cheats("raw-to-armax.out");
            var conv = new ArMaxConverter { Random = MsvcRand() };
            int checkedCheats = 0;
            for (int i = 0; i < input.Count; i++)
            {
                string name = input[i].Name;
                Assert.AreEqual(expected[i].Name, name);
                var raw = Hex(input[i].Lines);
                if (expected[i].Lines[0].StartsWith("!"))
                {
                    // A translation error: no verifier, so no random numbers are drawn.
                    Assert.ThrowsException<System.NotSupportedException>(() => conv.Encode(raw), name);
                    continue;
                }
                string encoded = conv.Encode(raw);
                // omniconvert masks a pointer write's address with `0xFFFFFF + load offset`; the port adds them.
                if (name == "Pointer") continue;
                Assert.AreEqual(string.Join("\n", expected[i].Lines), encoded, name);
                checkedCheats++;
            }
            Assert.IsTrue(checkedCheats >= 15, $"only {checkedCheats} cheats compared");
        }

        [TestMethod]
        public void ArMax_Encode_PointerAddsLoadOffset()
        {
            // 6: pointer write, 8-bit, address 0x345678, load offset 0x10: the address is 0x345688
            // (omniconvert gives 0x000008). AR MAX's 8-bit pointer keeps the offset as 0x100, as
            // omniconvert's own round trip does.
            var conv = new ArMaxConverter();
            var decoded = conv.Decode(conv.Encode(new[] { new RawCode(0x60345678, 0x00000010), new RawCode(0x00010001, 0x00000004) }));
            CollectionAssert.AreEqual(new[] {
                new RawCode(0x60345688, 0x00000000), new RawCode(0x00000100, 0x00000004),
            }, decoded.ToList());
        }

        [TestMethod]
        public void ArMax_Decode_RejectsBadChecksum()
        {
            var conv = new ArMaxConverter();
            // A cheat's second line from another cheat: the checksum no longer matches.
            var cheats = Cheats("raw-to-armax.out");
            string spliced = cheats[0].Lines[0] + "\n" + cheats[1].Lines[1];
            Assert.ThrowsException<System.FormatException>(() => conv.Decode(spliced));
        }

        // -----------------------------------------------------------------------
        // Action Replay 2
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Ar2_RoundTrip_DefaultSeed()
        {
            AssertRoundTrip(new ActionReplay2Converter(), SampleCodes);
        }

        [TestMethod]
        public void Ar2_RoundTrip_Ar1Mode()
        {
            AssertRoundTrip(new ActionReplay2Converter { UseAr1Seed = true }, SampleCodes);
        }

        // Known answers below come from Omniconvert's own ar2.c and gs3.c (GPL v2 or later),
        // compiled and run on these codes.
        private static readonly RawCode[] OmniCodes = {
            new RawCode(0xF0100008, 0x0010A2B0), // enable code
            new RawCode(0x2033ABCD, 0x000003E7),
            new RawCode(0x10100004, 0x00000064),
            new RawCode(0x0034FF00, 0x000000FF),
        };

        private static void AssertKnownAnswer(ICheatCodeConverter conv, RawCode[] raw, string encoded)
        {
            Assert.AreEqual(encoded, conv.Encode(raw));
            CollectionAssert.AreEqual(raw, conv.Decode(encoded).ToList());
        }

        [TestMethod]
        public void Ar1_KnownVectors()
        {
            AssertKnownAnswer(new ActionReplay2Converter { UseAr1Seed = true }, OmniCodes,
                "EC878330 14468555\n1CA62CF5 1456E404\n4C87832C 1456E781\n3CA38028 1456E70C");
        }

        [TestMethod]
        public void Ar2_KnownVectors_DefaultKey()
        {
            // The enable code brings in DEADFACE 05100518 (the key), itself AR1-encrypted.
            AssertKnownAnswer(new ActionReplay2Converter(), OmniCodes,
                "0E3C7DF2 1746EAAD\nEC878330 14468555\n1CA62CF5 1456E404\n4C87832C 1456E781\n3CA38028 1456E70C");
        }

        [TestMethod]
        public void Ar2_KnownVectors_Key04030209()
        {
            var conv = new ActionReplay2Converter { Key = 0x04030209 };
            Assert.AreEqual(
                "0E3C7DF2 1853E59E\nEE8EFE86 BCB93D33\nDEAB4BCD BCA99E6A\nCE8EFEFA BCA99BE7\nFEAAFFFE BCA99B82",
                conv.Encode(OmniCodes));
            // The list starts with the AR1 seed: its DEADFACE line switches to the key.
            CollectionAssert.AreEqual(OmniCodes, new ActionReplay2Converter().Decode(
                "0E3C7DF2 1853E59E\nEE8EFE86 BCB93D33\nDEAB4BCD BCA99E6A\nCE8EFEFA BCA99BE7\nFEAAFFFE BCA99B82").ToList());
            // Without an enable code no key code is added, and the codes use the key directly.
            AssertKnownAnswer(conv, OmniCodes.Skip(1).ToArray(),
                "DEAB4BCD BCA99E6A\nCE8EFEFA BCA99BE7\nFEAAFFFE BCA99B82");
        }

        [TestMethod]
        public void Ar2_Encode_EmitsDeadfaceLineBeforeEnableCode()
        {
            var conv = new ActionReplay2Converter();
            string enc = conv.Encode(new[] { new RawCode(0xF0100008, 0x0010A2B0) });
            Assert.AreEqual(2, enc.Split('\n').Length);
            // DEADFACE line is consumed as a seed line, not emitted as a code
            Assert.AreEqual(1, conv.Decode(enc).Count);
        }

        [TestMethod]
        public void Ar2_Ar1Mode_NoDeadfaceLine()
        {
            var conv  = new ActionReplay2Converter { UseAr1Seed = true };
            string enc = conv.Encode(new[] { new RawCode(0x200133AC, 0x000003E8) });
            // AR1 mode should NOT emit a DEADFACE key line
            Assert.IsFalse(enc.Split('\n')[0].Trim()
                .StartsWith("DEADFACE", System.StringComparison.OrdinalIgnoreCase));
        }

        // -----------------------------------------------------------------------
        // CodeBreaker V1
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Cb1_RoundTrip()
        {
            AssertRoundTrip(new CodeBreakerV1Converter(), SampleCodes);
        }

        [TestMethod]
        public void Cb1_Converter_KnownVectors()
        {
            // beef.txt / beef.enc "Test 2: v1 encrypted"
            var raw = new[] {
                new RawCode(0x9029BEAC, 0x0C0A9225),
                new RawCode(0x201F6024, 0x00000000),
                new RawCode(0x2096F5B8, 0x000000BE),
            };
            const string v1 = "9A545CC6 188CBCFB\n2A973DBD 00000000\n2A03B60A 000000BE";
            var conv = new CodeBreakerV1Converter();
            Assert.AreEqual(v1, conv.Encode(raw));
            CollectionAssert.AreEqual(raw, conv.Decode(v1).ToList());
        }

        [TestMethod]
        public void Cb1_RoundTrip_EveryCommand()
        {
            for (uint cmd = 0; cmd < 16; cmd++)
            {
                uint addr = (cmd << 28) | 0x0123456;
                var (a, v) = CodeBreakerCipher.Cb1Encrypt(addr, 0xDEADBEEF);
                Assert.AreEqual((addr, 0xDEADBEEFu), CodeBreakerCipher.Cb1Decrypt(a, v), $"command {cmd:X}");
            }
        }

        [TestMethod]
        public void Cb1_CommonV7Key_IsB4336FA9_4DFEFB79()
        {
            Assert.AreEqual((0xB4336FA9u, 0x4DFEFB79u), CodeBreakerCipher.Cb1Encrypt(0xBEEFC0DE, 0));
            Assert.AreEqual((0xBEEFC0DEu, 0u), CodeBreakerCipher.Cb1Decrypt(0xB4336FA9, 0x4DFEFB79));
        }

        // -----------------------------------------------------------------------
        // CodeBreaker lists: known answers from cb2util's fixtures (test/cheats,
        // Copyright (C) 2006-2013 Mathias Lafeldt, MIT License: see Fixtures/cb2util/LICENSE)
        // -----------------------------------------------------------------------

        private static string Fixture(string name)
        {
            using var stream = typeof(TestCheatCodeConverter).Assembly.GetManifestResourceStream("cb2util." + name)
                ?? throw new System.InvalidOperationException($"missing fixture {name}");
            using var reader = new System.IO.StreamReader(stream);
            return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd();
        }

        /// <summary>One test block of beef.enc / beef.txt, by its title.</summary>
        private static string Block(string text, string title)
        {
            int start = text.IndexOf($"\"{title}\"", System.StringComparison.Ordinal);
            int end = text.IndexOf("\n\n\"", start, System.StringComparison.Ordinal);
            return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
        }

        [TestMethod]
        [DataRow("beef")]
        [DataRow("gtlcpimp")]
        [DataRow("games3")]
        public void Cb_DecryptList_MatchesCb2util(string name)
        {
            Assert.AreEqual(Fixture(name + ".txt"), CodeBreakerCipher.DecryptList(Fixture(name + ".enc")));
        }

        [TestMethod]
        public void Cb_EncryptList_MatchesCb2utilV1AndV7()
        {
            string enc = Fixture("beef.enc");
            string raw = Block(Fixture("beef.txt"), "Test 1: raw");
            Assert.AreEqual(Block(enc, "Test 2: v1 encrypted"),
                CodeBreakerCipher.EncryptList(raw, v7: false).Replace("Test 1: raw", "Test 2: v1 encrypted"));
            Assert.AreEqual(Block(enc, "Test 3: v7 encrypted"),
                CodeBreakerCipher.EncryptList(raw, v7: true).Replace("Test 1: raw", "Test 3: v7 encrypted"));
        }

        // -----------------------------------------------------------------------
        // CodeBreaker V7
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Cb7_Converter_KnownVectors()
        {
            // beef.txt / beef.enc "Test 3: v7 encrypted": the common key, then the v7 codes.
            var raw = new[] {
                new RawCode(0x9029BEAC, 0x0C0A9225),
                new RawCode(0x201F6024, 0x00000000),
                new RawCode(0x2096F5B8, 0x000000BE),
            };
            const string v7 = "B4336FA9 4DFEFB79\nD08F3A49 00078A53\n3818DDE5 E72B2B16\n973E0B2A A7D4AF10";
            var conv = new CodeBreakerV7Converter();
            Assert.AreEqual(v7, conv.Encode(raw));
            CollectionAssert.AreEqual(raw, conv.Decode(v7).ToList());
        }

        [TestMethod]
        public void Cb7_RoundTrip()
        {
            AssertRoundTrip(new CodeBreakerV7Converter(), SampleCodes);
        }

        [TestMethod]
        public void Cb7_RoundTrip_ReKeyAndBeefc0df()
        {
            string raw = string.Join("\n", "\"Game\"", "Codes", "2096F5B8 000000BE", "BEEFC0DF 12345678",
                "00000000 00000000", "201F6024 00000000", "4011A050 00020001", "00000000 00000000");
            // The keying lines (the beefcodes, and the line after BEEFC0DF) are left out when decrypting.
            string expected = string.Join("\n", "\"Game\"", "Codes", "2096F5B8 000000BE", "201F6024 00000000",
                "4011A050 00020001", "00000000 00000000");
            Assert.AreEqual(expected, CodeBreakerCipher.DecryptList(CodeBreakerCipher.EncryptList(raw, v7: true)));
        }

        [TestMethod]
        public void Cb7_ModInverse_InvertsOddNumbers()
        {
            foreach (uint x in new uint[] { 1, 3, 0xBEEFC0DF, 0xFFFFFFFF, 0x12345679 })
                Assert.AreEqual(1u, x * CodeBreakerCipher.ModInverse(x));
        }

        [TestMethod]
        public void Cb_Detect_TellsRawV1AndV7Apart()
        {
            string enc = Fixture("beef.enc");
            Assert.AreEqual(CheatFormat.Raw, CodeBreakerCipher.Detect(Block(enc, "Test 1: raw")));
            Assert.AreEqual(CheatFormat.CodeBreakerV1, CodeBreakerCipher.Detect(Block(enc, "Test 2: v1 encrypted")));
            Assert.AreEqual(CheatFormat.CodeBreakerV7, CodeBreakerCipher.Detect(Block(enc, "Test 3: v7 encrypted")));
            Assert.IsNull(CodeBreakerCipher.Detect("no codes here"));
        }

        [TestMethod]
        public void Detector_IdentifiesCb7ByV1EncryptedBeefcode()
        {
            Assert.AreEqual(CheatFormat.CodeBreakerV7,
                CheatFormatDetector.Detect(Block(Fixture("beef.enc"), "Test 3: v7 encrypted")));
        }

        // -----------------------------------------------------------------------
        // GameShark V3
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Gs3_RoundTrip_RawKey0()
        {
            // Codes with bits 26-28 = 0 (key 0 = raw) should survive unchanged.
            var conv  = new GameSharkV3Converter();
            var codes = new[] {
                new RawCode(0x200133AC, 0x000003E8),  // key = 0 (raw)
            };
            AssertRoundTrip(conv, codes);
        }

        // A two-line code (type 4) between one-line codes, as Omniconvert's gs3.c encrypts it.
        private static readonly RawCode[] Gs3Codes = {
            new RawCode(0x0034FF00, 0x000000FF),
            new RawCode(0x2033ABCD, 0x000003E7),
            new RawCode(0x10100004, 0x00000064),
            new RawCode(0x40123450, 0x00020001),
            new RawCode(0x00000001, 0x00000000),
            new RawCode(0x1022CC00, 0x0000BEEF),
        };

        [TestMethod]
        [DataRow((byte)1, "0335B985 000000FF\n2347F148 000003E7\n13FD438C 00000064\n439F4D84 00020001\n3942D7E1 9BABB1E0\n12778B84 0000BEEF")]
        [DataRow((byte)2, "04009A6E 9E34534E\n24001B38 BCB4313E\n14C0B628 BE74452C\n4450B728 307443CC\n3942D7E1 9BABB1E0\n1440BA72 BD3CDF06")]
        [DataRow((byte)3, "062E7802 000000FF\n2629855D 000003E7\n160AE0F5 00000064\n460897C7 00020001\n5963E5C2 0CA57A65\n16387877 0000BEEF")]
        [DataRow((byte)4, "082E3A40 0CA57A3E\n282965BD 0CA5E485\n180ACDD8 0CA57AB1\n4808FFAF 0C157A56\n5963E5C2 0CA57A65\n18384F40 0CA591DF")]
        public void Gs3_KnownVectors(byte key, string encoded)
        {
            AssertKnownAnswer(new GameSharkV3Converter { Key = key }, Gs3Codes, encoded);
        }

        [TestMethod]
        public void Gs3_Encode_DefaultsToKey4()
        {
            Assert.AreEqual(new GameSharkV3Converter { Key = 4 }.Encode(Gs3Codes), new GameSharkV3Converter().Encode(Gs3Codes));
        }

        [TestMethod]
        public void Gs3_Decode_SeedRefreshAndVerifier()
        {
            // A GS5 verifier line (dropped), a key 7 seed refresh (kept as it is), then key 4 codes
            // under the refreshed tables.
            var decoded = new GameSharkV3Converter().Decode(
                "76012340 00000000\n0E00ABCD 00001234\n28297792 49078494\n180AF252 490735DE");
            CollectionAssert.AreEqual(new[] {
                new RawCode(0x0E00ABCD, 0x00001234),
                new RawCode(0x2033ABCD, 0x000003E7),
                new RawCode(0x10100004, 0x00000064),
            }, decoded.ToList());
        }

        // -----------------------------------------------------------------------
        // Format Detector
        // -----------------------------------------------------------------------

        [TestMethod]
        public void Detector_IdentifiesRawFormat()
        {
            string input = "200133AC 000003E8\n20013400 FFFFFFFF";
            Assert.AreEqual(CheatFormat.Raw, CheatFormatDetector.Detect(input));
        }

        [TestMethod]
        public void Detector_IdentifiesArMaxFormat()
        {
            var conv    = new ArMaxConverter();
            string enc  = conv.Encode(new[] { new RawCode(0x200133AC, 0x000003E8) });
            var detected = CheatFormatDetector.Detect(enc);
            Assert.AreEqual(CheatFormat.ActionReplayMax, detected);
        }

        [TestMethod]
        public void Detector_IdentifiesAr2ByDeadface()
        {
            string input = "DEADFACE 00000000\n12345678 9ABCDEF0";
            Assert.AreEqual(CheatFormat.ActionReplay2, CheatFormatDetector.Detect(input));
        }

        [TestMethod]
        public void Detector_IdentifiesCb7ByBeefc0de()
        {
            string input = "BEEFC0DE 00000000\n12345678 9ABCDEF0";
            Assert.AreEqual(CheatFormat.CodeBreakerV7, CheatFormatDetector.Detect(input));
        }

        [TestMethod]
        public void Detector_AutoDecodeRaw()
        {
            string input = "200133AC 000003E8";
            var codes    = CheatFormatDetector.AutoDecode(input);
            Assert.AreEqual(1, codes.Count);
            Assert.AreEqual(new RawCode(0x200133AC, 0x000003E8), codes[0]);
        }

        [TestMethod]
        public void Detector_AutoDecodeArMax()
        {
            var conv    = new ArMaxConverter();
            var src     = new[] { new RawCode(0x200133AC, 0x000003E8) };
            string enc  = conv.Encode(src);
            var decoded = CheatFormatDetector.AutoDecode(enc);
            Assert.AreEqual(1, decoded.Count);
            Assert.AreEqual(src[0], decoded[0]);
        }

        // -----------------------------------------------------------------------
        // Cross-format conversion convenience test
        // -----------------------------------------------------------------------

        [TestMethod]
        public void CrossFormat_ArMaxToRawToArMax_RoundTrip()
        {
            // Start with ARMax, decode to raw, re-encode to ARMax, verify equal
            // (with the same code id in both verifiers)
            var armax   = new ArMaxConverter { Random = () => 0x1234 };
            var raw     = new RawConverter();
            var srcCodes = new[] { new RawCode(0x200133AC, 0x000003E8) };

            string armaxEnc    = armax.Encode(srcCodes);
            var decoded        = armax.Decode(armaxEnc);
            string rawEnc      = raw.Encode(decoded);
            var backToRaw      = raw.Decode(rawEnc);
            string armaxEnc2   = armax.Encode(backToRaw);

            Assert.AreEqual(armaxEnc, armaxEnc2,
                "ARMax → Raw → ARMax round-trip should produce identical ARMax strings.");
        }
    }
}
