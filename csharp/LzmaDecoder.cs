using System;
using System.IO;

namespace SchoolTunnel
{
    /// <summary>
    /// Compact pure-C# LZMA1 (FORMAT_ALONE) decoder for .NET Framework 4.8.
    /// </summary>
    public static class LzmaHelper
    {
        public static byte[] Decompress(Stream input)
        {
            byte[] header = new byte[13];
            if (ReadExact(input, header, 0, 13) != 13)
                throw new InvalidDataException("Invalid LZMA header.");

            int d = header[0];
            if (d >= 9 * 5 * 5) throw new InvalidDataException("Invalid LZMA properties.");
            int lc = d % 9;
            d /= 9;
            int lp = d % 5;
            int pb = d / 5;

            uint dictSize = BitConverter.ToUInt32(header, 1);
            if (dictSize < 1) dictSize = 1;
            long outSize = BitConverter.ToInt64(header, 5);
            if (outSize < 0) throw new InvalidDataException("Unknown LZMA output size not supported.");

            var outStream = new MemoryStream((int)outSize);
            Decode(input, outStream, lc, lp, pb, (int)dictSize, outSize);
            return outStream.ToArray();
        }

        private static int ReadExact(Stream s, byte[] buf, int off, int len)
        {
            int total = 0;
            while (total < len)
            {
                int r = s.Read(buf, off + total, len - total);
                if (r <= 0) break;
                total += r;
            }
            return total;
        }

        private const int NumStates = 12;
        private const int NumPosStatesMax = 16;
        private const int NumLenToPosStates = 4;
        private const int NumPosSlotBits = 6;
        private const int NumAlignBits = 4;
        private const int StartPosModelIndex = 4;
        private const int EndPosModelIndex = 14;
        private const int NumFullDistances = 1 << (EndPosModelIndex / 2);
        private const int MatchMinLen = 2;

        private struct BitDecoder
        {
            public uint Prob;
            public void Init() { Prob = 1024; }
            public uint Decode(RangeDecoder rc)
            {
                uint newBound = (rc.Range >> 11) * Prob;
                if (rc.Code < newBound)
                {
                    rc.Range = newBound;
                    Prob += (2048 - Prob) >> 5;
                    if (rc.Range < 0x01000000) rc.Normalize();
                    return 0;
                }
                else
                {
                    rc.Range -= newBound;
                    rc.Code -= newBound;
                    Prob -= Prob >> 5;
                    if (rc.Range < 0x01000000) rc.Normalize();
                    return 1;
                }
            }
        }

        private sealed class RangeDecoder
        {
            public uint Range = 0xFFFFFFFF;
            public uint Code;
            private readonly Stream _s;

            public RangeDecoder(Stream s)
            {
                _s = s;
                for (int i = 0; i < 5; i++)
                {
                    int b = s.ReadByte();
                    if (b < 0) throw new EndOfStreamException();
                    Code = (Code << 8) | (uint)b;
                }
            }

            public void Normalize()
            {
                int b = _s.ReadByte();
                Code = (Code << 8) | (uint)(b < 0 ? 0 : b);
                Range <<= 8;
            }

            public uint DecodeDirectBits(int numTotalBits)
            {
                uint res = 0;
                for (int i = numTotalBits; i > 0; i--)
                {
                    Range >>= 1;
                    uint t = (Code - Range) >> 31;
                    Code -= Range & (t - 1);
                    res = (res << 1) | (1 - t);
                    if (Range < 0x01000000) Normalize();
                }
                return res;
            }
        }

        private sealed class BitTreeDecoder
        {
            private readonly BitDecoder[] _models;
            private readonly int _numBitLevels;

            public BitTreeDecoder(int numBitLevels)
            {
                _numBitLevels = numBitLevels;
                _models = new BitDecoder[1 << numBitLevels];
                for (int i = 0; i < _models.Length; i++) _models[i].Init();
            }

            public uint Decode(RangeDecoder rc)
            {
                uint m = 1;
                for (int i = _numBitLevels; i > 0; i--)
                    m = (m << 1) + _models[m].Decode(rc);
                return m - (1u << _numBitLevels);
            }

            public uint ReverseDecode(RangeDecoder rc)
            {
                uint m = 1, symbol = 0;
                for (int i = 0; i < _numBitLevels; i++)
                {
                    uint bit = _models[m].Decode(rc);
                    m = (m << 1) + bit;
                    symbol |= bit << i;
                }
                return symbol;
            }

            public static uint ReverseDecode(BitDecoder[] models, uint startIndex, RangeDecoder rc, int numBitLevels)
            {
                uint m = 1, symbol = 0;
                for (int i = 0; i < numBitLevels; i++)
                {
                    uint bit = models[startIndex + m].Decode(rc);
                    m = (m << 1) + bit;
                    symbol |= bit << i;
                }
                return symbol;
            }
        }

        private sealed class LenDecoder
        {
            private BitDecoder _choice;
            private BitDecoder _choice2;
            private readonly BitTreeDecoder[] _low = new BitTreeDecoder[NumPosStatesMax];
            private readonly BitTreeDecoder[] _mid = new BitTreeDecoder[NumPosStatesMax];
            private readonly BitTreeDecoder _high = new BitTreeDecoder(8);

            public LenDecoder(int numPosStates)
            {
                _choice.Init();
                _choice2.Init();
                for (int i = 0; i < numPosStates; i++)
                {
                    _low[i] = new BitTreeDecoder(3);
                    _mid[i] = new BitTreeDecoder(3);
                }
            }

            public uint Decode(RangeDecoder rc, uint posState)
            {
                if (_choice.Decode(rc) == 0) return _low[posState].Decode(rc);
                if (_choice2.Decode(rc) == 0) return 8 + _mid[posState].Decode(rc);
                return 16 + _high.Decode(rc);
            }
        }

        private static void Decode(Stream input, MemoryStream output, int lc, int lp, int pb, int dictSize, long outSize)
        {
            int numPosStates = 1 << pb;
            uint posStateMask = (uint)(numPosStates - 1);
            uint lpMask = (uint)((1 << lp) - 1);
            int lcShift = 8 - lc;

            var rc = new RangeDecoder(input);
            var isMatch = new BitDecoder[NumStates << 4];
            var isRep = new BitDecoder[NumStates];
            var isRepG0 = new BitDecoder[NumStates];
            var isRepG1 = new BitDecoder[NumStates];
            var isRepG2 = new BitDecoder[NumStates];
            var isRep0Long = new BitDecoder[NumStates << 4];
            for (int i = 0; i < isMatch.Length; i++) isMatch[i].Init();
            for (int i = 0; i < NumStates; i++)
            {
                isRep[i].Init(); isRepG0[i].Init(); isRepG1[i].Init(); isRepG2[i].Init();
            }
            for (int i = 0; i < isRep0Long.Length; i++) isRep0Long[i].Init();

            var posSlotDecoders = new BitTreeDecoder[NumLenToPosStates];
            for (int i = 0; i < NumLenToPosStates; i++) posSlotDecoders[i] = new BitTreeDecoder(NumPosSlotBits);
            var posDecoders = new BitDecoder[NumFullDistances - EndPosModelIndex];
            for (int i = 0; i < posDecoders.Length; i++) posDecoders[i].Init();
            var posAlignDecoder = new BitTreeDecoder(NumAlignBits);

            var lenDecoder = new LenDecoder(numPosStates);
            var repLenDecoder = new LenDecoder(numPosStates);

            int numLitCoders = 1 << (lc + lp);
            var litDecoders = new BitDecoder[numLitCoders * 0x300];
            for (int i = 0; i < litDecoders.Length; i++) litDecoders[i].Init();

            byte[] buf = new byte[outSize];
            long nowPos = 0;
            uint state = 0;
            uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
            byte prevByte = 0;

            while (nowPos < outSize)
            {
                uint posState = (uint)nowPos & posStateMask;
                if (isMatch[(state << 4) + posState].Decode(rc) == 0)
                {
                    int litIdx = (int)((((uint)nowPos & lpMask) << lc) + ((uint)prevByte >> lcShift)) * 0x300;
                    uint symbol = 1;
                    if (state >= 7)
                    {
                        byte matchByte = buf[nowPos - rep0 - 1];
                        do
                        {
                            uint matchBit = (uint)((matchByte >> 7) & 1);
                            matchByte <<= 1;
                            uint bit = litDecoders[litIdx + (int)(((1 + matchBit) << 8) + symbol)].Decode(rc);
                            symbol = (symbol << 1) | bit;
                            if (matchBit != bit) break;
                        } while (symbol < 0x100);
                    }
                    while (symbol < 0x100)
                        symbol = (symbol << 1) | litDecoders[litIdx + (int)symbol].Decode(rc);

                    prevByte = (byte)symbol;
                    buf[nowPos++] = prevByte;
                    state = state < 4 ? 0u : (state < 10 ? state - 3 : state - 6);
                }
                else
                {
                    uint len;
                    if (isRep[state].Decode(rc) == 1)
                    {
                        if (isRepG0[state].Decode(rc) == 0)
                        {
                            if (isRep0Long[(state << 4) + posState].Decode(rc) == 0)
                            {
                                state = state < 7 ? 9u : 11u;
                                prevByte = buf[nowPos - rep0 - 1];
                                buf[nowPos++] = prevByte;
                                continue;
                            }
                        }
                        else
                        {
                            uint distance;
                            if (isRepG1[state].Decode(rc) == 0) distance = rep1;
                            else
                            {
                                if (isRepG2[state].Decode(rc) == 0) distance = rep2;
                                else { distance = rep3; rep3 = rep2; }
                                rep2 = rep1;
                            }
                            rep1 = rep0;
                            rep0 = distance;
                        }
                        len = repLenDecoder.Decode(rc, posState) + MatchMinLen;
                        state = state < 7 ? 8u : 11u;
                    }
                    else
                    {
                        rep3 = rep2; rep2 = rep1; rep1 = rep0;
                        len = MatchMinLen + lenDecoder.Decode(rc, posState);
                        state = state < 7 ? 7u : 10u;
                        uint lenToPosState = len - MatchMinLen;
                        if (lenToPosState >= NumLenToPosStates) lenToPosState = NumLenToPosStates - 1;
                        uint posSlot = posSlotDecoders[lenToPosState].Decode(rc);
                        if (posSlot >= StartPosModelIndex)
                        {
                            int numDirectBits = (int)((posSlot >> 1) - 1);
                            rep0 = (2 | (posSlot & 1)) << numDirectBits;
                            if (posSlot < EndPosModelIndex)
                                rep0 += BitTreeDecoder.ReverseDecode(posDecoders, rep0 - posSlot - 1, rc, numDirectBits);
                            else
                            {
                                rep0 += rc.DecodeDirectBits(numDirectBits - NumAlignBits) << NumAlignBits;
                                rep0 += posAlignDecoder.ReverseDecode(rc);
                            }
                        }
                        else rep0 = posSlot;
                    }

                    for (uint i = 0; i < len && nowPos < outSize; i++)
                    {
                        prevByte = buf[nowPos - rep0 - 1];
                        buf[nowPos++] = prevByte;
                    }
                }
            }
            output.Write(buf, 0, buf.Length);
        }
    }
}
