using System;
using System.Collections.Generic;

namespace CodeDesigner.Ps2.CheatEngine
{
    /// <summary>
    /// Translates code types between the standard (raw) PS2 commands and Action Replay MAX's own.
    /// <para>
    /// Ported to C# from <c>translate.c</c> in the Omniconvert project (Copyright © 2008 Pyriel;
    /// GPL v2 or later), for the standard device only. Two slips in the original are fixed, as in
    /// Code Designer Studio's port (marked "Fixed:"): a pointer write's address adds its load
    /// offset (omniconvert masks with the sum), and a "resume" line ends an AR MAX test block.
    /// </para>
    /// </summary>
    internal static class ArMaxTranslator
    {
        /// <summary>Omniconvert's translation errors, by number (1 based).</summary>
        private static readonly string[] Errors = {
            "Code contains a value increment larger than allowed by the target device.",
            "The target device does not support the copy bytes command.",
            "The target device does not support pointer writes with more than one offset.",
            "The target device does not allow 32-bit pointer writes with offsets.",
            "The target device does not allow offsets > 0xFFFF on 16-bit pointers.",
            "The target device does not allow offsets > 0xFFFFFF on 8-bit pointers.",
            "The target device does not support bitwise operations (type 7).",
            "The target device does not support timer codes.",
            "The target device does not support the all-off test command.",
            "The target device does not support the comparison specified by the test command.",
            "Single line fill codes are not handled yet.",
            "The target device does not support the size indicated in the pointer write.",
            "The target device does not support the comparison specified by the test command.",
            "The target device does not support the size specified by the test command.",
            "The target device does not support the size specified by the multi-address write.",
        };

        private const int ErrInvalidCode = 0xFFFF;
        private const int ErrValueIncrement = 1;
        private const int ErrCopyBytes = 2;
        private const int ErrOffsetValue32 = 4;
        private const int ErrOffsetValue16 = 5;
        private const int ErrOffsetValue8 = 6;
        private const int ErrBitwise = 7;
        private const int ErrTimer = 8;
        private const int ErrAllOff = 9;
        private const int ErrTestType = 10;
        private const int ErrTestSize = 14;
        private const int ErrMaWriteSize = 15;

        /// <summary>An error number as text.</summary>
        public static string ErrorText(int error) =>
            error >= 1 && error <= Errors.Length
                ? Errors[error - 1]
                : "The code has an invalid number of 8-digit values, or could not be decrypted.";

        // Standard commands
        private const int WriteByte = 0, WriteHalf = 1, WriteWord = 2, IncrementWrite = 3, WriteWordMulti = 4,
            CopyBytes = 5, PointerWrite = 6, Bitwise = 7, MlTest = 8, CondHook = 9, MlWriteWord = 10, Timer = 11,
            TestAll = 12, TestSingle = 13, TestMulti = 14, UncondHook = 15;

        private const int SizeByte = 0, SizeHalf = 1, SizeWord = 2;

        // AR MAX types and subtypes
        private const int ArmWrite = 0, ArmEqual = 1, ArmNotEqual = 2, ArmLessSigned = 3, ArmGreaterSigned = 4,
            ArmLessUnsigned = 5, ArmGreaterUnsigned = 6, ArmAnd = 7;
        private const int ArmDirect = 0, ArmPointer = 1, ArmIncrement = 2, ArmHook = 3;
        private const int ArmSkip1 = 0, ArmSkip2 = 1, ArmSkipN = 2, ArmSkipAllInv = 3;
        private const uint ArmCmdSpecial = 0;
        private const uint ArmCmdResume = 0x40000000;
        private const uint ArmMaxIncrement = 127;
        private const uint ArmEnableStd = 0x0003FF00;
        private const uint ArmEnableInt = 0x0002FF01;

        private static readonly int[] StdSize = { SizeByte, SizeByte, SizeHalf, SizeHalf, SizeWord, SizeWord, SizeWord };
        private static readonly int[] StdCompToArm = { ArmEqual, ArmNotEqual, ArmLessUnsigned, ArmGreaterUnsigned, ArmAnd, ArmAnd };
        private static readonly uint[] ValMask = { 0xFF, 0xFFFF, 0xFFFFFFFF };

        private static uint Addr(uint a) => a & 0x01FFFFFF;
        private static uint LoHalf(uint a) => a & 0xFFFF;
        private static uint HiHalf(uint a) => (a >> 16) & 0xFFFF;
        private static uint LoByte(uint a) => a & 0xFF;
        private static uint HiByte(uint a) => (a >> 24) & 0xFF;
        private static int ArmType(uint a) => (int)((a >> 27) & 7);
        private static int ArmSubtype(uint a) => (int)((a >> 30) & 3);
        private static int ArmSize(uint a) => (int)((a >> 25) & 3);
        private static uint MakeArm(int type, int subtype, int size) =>
            ((uint)subtype << 30) | ((uint)type << 27) | ((uint)size << 25);
        private static uint MakeStd(int cmd) => (uint)cmd << 28;
        private static uint MakeWord32(uint v, int size) => size == 0 ? (v << 24) | (v << 16) | (v << 8) | v : (v << 16) | v;
        private static uint MakeHalf(uint v, int size) => size == 0 ? ((v << 8) | v) & 0xFFFF : v;
        private static uint Mask(int size) => size < ValMask.Length ? ValMask[size] : 0xFFFFFFFF;

        private sealed class Ctx
        {
            public required List<uint> Src;
            public readonly List<uint> Dest = new();
            public int I;
            public uint At(int index) => index < Src.Count ? Src[index] : 0;
        }

        /// <summary>Standard codes as AR MAX codes; throws <see cref="NotSupportedException"/> on a code it cannot translate.</summary>
        public static List<uint> StdToMax(List<uint> code) => Run(code, StdToMax);

        /// <summary>AR MAX codes as standard codes; throws <see cref="NotSupportedException"/> on a code it cannot translate.</summary>
        public static List<uint> MaxToStd(List<uint> code) => Run(code, MaxToStd);

        private static List<uint> Run(List<uint> code, Func<Ctx, int> step)
        {
            var c = new Ctx { Src = code };
            while (c.I < code.Count)
            {
                int error = step(c);
                if (error != 0) throw new NotSupportedException(ErrorText(error));
            }
            return c.Dest;
        }

        private static int StdToMax(Ctx c)
        {
            var code = c.Src;
            var dest = c.Dest;
            int at = c.I;
            int command = (int)(code[at] >> 28);
            int ret = 0;
            switch (command)
            {
                case WriteByte:
                case WriteHalf:
                case WriteWord:
                    dest.Add(MakeArm(ArmWrite, ArmDirect, command) | Addr(code[at]));
                    dest.Add(c.At(at + 1));
                    c.I += 2;
                    break;
                case IncrementWrite:
                {
                    int tmp = (int)((code[at] >> 20) & 7);
                    int size = StdSize[tmp];
                    bool decrement = (tmp & 1) != 0;
                    uint value;
                    int trans;
                    if (size == SizeWord)
                    {
                        trans = 4;
                        if (at + 4 >= code.Count) { ret = ErrInvalidCode; break; }
                        value = code[at + 2];
                    }
                    else
                    {
                        value = LoHalf(code[at]);
                        trans = 2;
                    }
                    dest.Add(MakeArm(ArmWrite, ArmIncrement, size) | Addr(c.At(at + 1)));
                    dest.Add(decrement ? ~value + 1 : value);
                    c.I += trans;
                    break;
                }
                case WriteWordMulti:
                {
                    if (at + 4 > code.Count) { ret = ErrInvalidCode; break; }
                    uint increment = code[at + 3];
                    if (increment > ArmMaxIncrement) { ret = ErrValueIncrement; break; }
                    dest.Add(ArmCmdSpecial);
                    dest.Add(MakeArm(ArmWrite, 2, SizeWord) | Addr(code[at]));
                    dest.Add(code[at + 2]);
                    dest.Add(((increment & 0xFF) << 24) | (HiHalf(code[at + 1]) << 16) | LoHalf(code[at + 1]));
                    c.I += 4;
                    break;
                }
                case CopyBytes:
                    c.I += 4;
                    ret = ErrCopyBytes;
                    break;
                case PointerWrite:
                {
                    if (at + 4 > code.Count) { ret = ErrInvalidCode; break; }
                    int size = (int)(HiByte(code[at]) & 0xF);
                    // Fixed: the original reads `code & 0xFFFFFF + load offset`, masking with the sum.
                    uint address = (code[at] & 0xFFFFFF) + code[at + 1];
                    uint offset = code[at + 2];
                    uint value = code[at + 3] & Mask(size);
                    c.I += 4;
                    if (size == SizeWord && offset > 0) { ret = ErrOffsetValue32; break; }
                    if (size == SizeHalf && offset > 0xFFFF) { ret = ErrOffsetValue16; break; }
                    if (size == SizeByte && offset > 0xFFFFFF) { ret = ErrOffsetValue8; break; }
                    dest.Add(MakeArm(ArmWrite, ArmPointer, size) | address);
                    dest.Add((offset << 16) | value);
                    break;
                }
                case Bitwise:
                    c.I += 2;
                    ret = ErrBitwise;
                    break;
                case MlTest:
                {
                    dest.Add(MakeArm(ArmEqual, ArmSkip1, SizeHalf) | Addr(code[at]));
                    dest.Add(LoHalf(c.At(at + 1)));
                    int hold = dest.Count - 2;
                    int skip = (int)(HiHalf(c.At(at + 1)) << 1) + at + 2;
                    c.I += 2;
                    int lines = 0;
                    while (c.I < code.Count && c.I < skip)
                    {
                        ret = StdToMax(c);
                        if (ret != 0) break;
                        lines++;
                    }
                    if (ret == 0 && lines > 1)
                    {
                        if (lines == 2)
                        {
                            dest[hold] = MakeArm(ArmEqual, ArmSkip2, SizeHalf) | Addr(dest[hold]);
                        }
                        else
                        {
                            dest[hold] = MakeArm(ArmEqual, ArmSkipN, SizeHalf) | Addr(dest[hold]);
                            dest.Add(ArmCmdSpecial);
                            dest.Add(ArmCmdResume);
                        }
                    }
                    break;
                }
                case CondHook:
                    dest.Add(MakeArm(ArmEqual, ArmSkip1, SizeWord) | Addr(code[at]));
                    dest.Add(c.At(at + 1));
                    dest.Add(MakeArm(ArmWrite, ArmHook, SizeWord) | Addr(code[at]));
                    dest.Add(ArmEnableStd);
                    c.I += 2;
                    break;
                case MlWriteWord:
                    dest.Add(MakeArm(ArmWrite, ArmDirect, SizeWord) | Addr(code[at]));
                    dest.Add(c.At(at + 1));
                    c.I += 2;
                    break;
                case Timer:
                    c.I += 2;
                    ret = ErrTimer;
                    break;
                case TestAll:
                    c.I += 2;
                    ret = ErrAllOff;
                    break;
                case TestSingle:
                {
                    int tmp = (int)((c.At(at + 1) >> 20) & 7);
                    if (tmp > 5 || tmp == 4) { ret = ErrTestType; break; }
                    dest.Add(MakeArm(StdCompToArm[tmp], ArmSkip1, SizeHalf) | Addr(code[at]));
                    dest.Add(LoHalf(c.At(at + 1)));
                    c.I += 2;
                    break;
                }
                case TestMulti:
                {
                    int tmp = (int)((c.At(at + 1) >> 28) & 7);
                    if (tmp > 5 || tmp == 4) { ret = ErrTestType; break; }
                    int skip = (int)(HiHalf(code[at]) & 0xFFF);
                    int count = skip <= 2 ? skip - 1 : ArmSkipN;
                    dest.Add(MakeArm(StdCompToArm[tmp], count & 3, SizeHalf) | Addr(c.At(at + 1)));
                    dest.Add(LoHalf(code[at]));
                    c.I += 2;
                    if (skip > 2)
                    {
                        skip = (skip << 1) + c.I;
                        while (c.I < code.Count && c.I < skip)
                        {
                            ret = StdToMax(c);
                            if (ret != 0) break;
                        }
                        if (ret == 0)
                        {
                            dest.Add(ArmCmdSpecial);
                            dest.Add(ArmCmdResume);
                        }
                    }
                    break;
                }
                case UncondHook:
                {
                    uint address = Addr(code[at]);
                    uint value = ArmEnableStd;
                    uint target = c.At(at + 1);
                    if (address == 0x100008 || address == 0x100000 || address == 0x200000 || address == 0x200008)
                    {
                        if (target == 0x1FD || target == 0xE) value = ArmEnableInt;
                        else address = target & 0x1FFFFFC;
                    }
                    dest.Add(MakeArm(ArmWrite, ArmHook, SizeWord) | address);
                    dest.Add(value);
                    c.I += 2;
                    break;
                }
            }
            return ret;
        }

        /// <summary>Fills count units of a size with a value, in the largest writes that fit (transSmash).</summary>
        private static void Smash(List<uint> dest, int size, uint address, uint value, uint fillcount)
        {
            long bytes = (long)fillcount << size;
            if (fillcount == 1)
            {
                dest.Add(MakeStd(size) | address);
                dest.Add(value);
                return;
            }
            void Write(int s, uint v, int n)
            {
                dest.Add(MakeStd(s) | address);
                dest.Add(v);
                address += (uint)n;
                bytes -= n;
            }
            while (bytes > 0)
            {
                if (address % 4 == 0)
                {
                    if (bytes > 12)
                    {
                        long count = (bytes - bytes % 4) / 4;
                        dest.Add(MakeStd(WriteWordMulti) | address);
                        dest.Add(((uint)count << 16) | 1);
                        dest.Add(MakeWord32(value, size));
                        dest.Add(0);
                        address += (uint)(count * 4);
                        bytes -= count * 4;
                    }
                    else if (bytes >= 4) Write(SizeWord, MakeWord32(value, size), 4);
                    else if (bytes >= 2) Write(SizeHalf, MakeHalf(value, size), 2);
                    else Write(SizeByte, value, 1);
                }
                else if (address % 2 == 0)
                {
                    if (bytes >= 2) Write(SizeHalf, MakeHalf(value, size), 2);
                    else Write(SizeByte, value, 1);
                }
                else
                {
                    Write(SizeByte, value, 1);
                }
            }
        }

        /// <summary>A multi-address write with a skip or value increment, line by line (transExplode).</summary>
        private static void Explode(List<uint> dest, int size, uint address, uint value, uint fillcount, uint skip, uint increment)
        {
            if (skip == 1 && increment == 0)
            {
                Smash(dest, size, address, value, fillcount);
                return;
            }
            if (fillcount == 1)
            {
                dest.Add(MakeStd(size) | address);
                dest.Add(value);
                return;
            }
            while (fillcount-- > 0)
            {
                dest.Add(MakeStd(size) | address);
                dest.Add(value);
                address += (1u << size) * skip;
                value += increment;
            }
        }

        private static int MaxToStd(Ctx c)
        {
            var code = c.Src;
            var dest = c.Dest;
            int at = c.I;
            int ret = 0;
            if (code[at] == ArmCmdSpecial)
            {
                if (c.At(at + 1) == ArmCmdResume)
                {
                    c.I += 2;
                    return 0;
                }
                uint hi = HiByte(c.At(at + 1));
                if (at + 3 >= code.Count) return ErrInvalidCode;
                if (hi >= 0x84 && hi <= 0x85)
                {
                    dest.Add(MakeStd(WriteWordMulti) | Addr(code[at + 1]));
                    dest.Add((LoByte(HiHalf(code[at + 3])) << 16) | LoHalf(code[at + 3]));
                    dest.Add(code[at + 2]);
                    dest.Add(HiByte(code[at + 3]));
                    c.I += 4;
                    return 0;
                }
                if (hi >= 0x80 && hi <= 0x83)
                {
                    Explode(dest, ArmSize(code[at + 1]), Addr(code[at + 1]), code[at + 2],
                        LoByte(HiHalf(code[at + 3])), LoHalf(code[at + 3]), HiByte(code[at + 3]));
                    c.I += 4;
                    return 0;
                }
                c.I += 2;
                return ErrMaWriteSize;
            }

            uint word = code[at];
            uint arg = c.At(at + 1);
            int type = ArmType(word);
            int subtype = ArmSubtype(word);
            int size = ArmSize(word);
            if (type == ArmWrite)
            {
                switch (subtype)
                {
                    case ArmDirect:
                    {
                        uint count, value;
                        if (size == SizeByte) { count = arg >> 8; value = LoByte(arg); }
                        else if (size == SizeHalf) { count = HiHalf(arg); value = LoHalf(arg); }
                        else { count = 0; value = arg; }
                        if (count > 0) Smash(dest, size, Addr(word), value, count);
                        else
                        {
                            dest.Add(MakeStd(size) | Addr(word));
                            dest.Add(value);
                        }
                        c.I += 2;
                        break;
                    }
                    case ArmPointer:
                    {
                        uint offset, value;
                        if (size == SizeByte) { offset = arg >> 8; value = LoByte(arg); }
                        else if (size == SizeHalf) { offset = HiHalf(arg); value = LoHalf(arg); }
                        else { offset = 0; value = arg; }
                        dest.Add(MakeStd(PointerWrite) | (word & 0xFFFFFF));
                        dest.Add(word & 0x1000000);
                        dest.Add(offset);
                        dest.Add(value);
                        c.I += 2;
                        break;
                    }
                    case ArmIncrement:
                    {
                        uint tmp = (uint)(size << 1);
                        dest.Add(size < SizeWord
                            ? MakeStd(IncrementWrite) | (tmp << 20) | (arg & ValMask[size])
                            : MakeStd(IncrementWrite) | (tmp << 20));
                        dest.Add(Addr(word));
                        c.I += 2;
                        break;
                    }
                    case ArmHook:
                        if (at > 0 && ArmType(code[at - 2]) == ArmEqual && ArmSubtype(code[at - 2]) == ArmSkip1
                            && Addr(code[at - 2]) == Addr(word))
                        {
                            dest[dest.Count - 2] = MakeStd(CondHook) | Addr(word);
                        }
                        else
                        {
                            dest.Add(MakeStd(UncondHook) | Addr(word));
                            dest.Add(Addr(word) + 3);
                        }
                        c.I += 2;
                        break;
                }
                return ret;
            }

            // Tests
            if (type == ArmLessSigned || type == ArmGreaterSigned || subtype == ArmSkipAllInv || type == ArmAnd)
                ret = ErrTestType;
            if (size == SizeByte) ret = ErrTestSize;
            bool trans = false;
            if (size == SizeWord)
            {
                if (type == ArmEqual)
                {
                    if (at + 2 < code.Count)
                    {
                        if (ArmType(code[at + 2]) == ArmWrite && ArmSubtype(code[at + 2]) == ArmHook)
                        {
                            dest.Add(MakeStd(CondHook) | Addr(word));
                            dest.Add(arg);
                            trans = true;
                            c.I += 4;
                        }
                        else ret = ErrTestSize;
                    }
                    else ret = ErrInvalidCode;
                }
                else ret = ErrTestSize;
            }
            if (ret == 0 && !trans)
            {
                uint address = Addr(word);
                uint value = arg & ValMask[size];
                if (type <= ArmNotEqual) type--;
                else type -= 3;
                int skip = subtype == ArmSkip1 ? 2 : subtype == ArmSkip2 ? 4 : code.Count;
                int output = dest.Count;
                int stdSize = size == SizeHalf ? 0 : 1;
                dest.Add(0);
                dest.Add(address | ((uint)type << 28));
                c.I += 2;
                int first = dest.Count;
                skip += c.I;
                while (c.I < code.Count && c.I < skip)
                {
                    // Fixed: the original compares the same word with both markers, so a "resume" never ended the block.
                    if (code[c.I] == ArmCmdSpecial && c.At(c.I + 1) == ArmCmdResume)
                    {
                        c.I += 2;
                        break;
                    }
                    ret = MaxToStd(c);
                    if (ret != 0) break;
                }
                int lines = (dest.Count - first) >> 1;
                if (lines == 1)
                {
                    dest[output] = MakeStd(TestSingle) | address;
                    dest[output + 1] = ((uint)type << 20) | ((uint)stdSize << 16) | value;
                }
                else
                {
                    dest[output] = MakeStd(TestMulti) | ((uint)stdSize << 24) | ((uint)lines << 16) | value;
                }
            }
            return ret;
        }
    }
}
