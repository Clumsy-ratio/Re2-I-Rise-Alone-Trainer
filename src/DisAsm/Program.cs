
using System;
using System.Collections.Generic;
using Iced.Intel;

class Program
{
    static byte[] File;
    static long ImageBase;
    static List<(uint va, uint vsize, uint rawPtr, uint rawSize, string name)> Secs = new();

    static long RvaToOff(long rva)
    {
        foreach (var s in Secs)
            if (rva >= s.va && rva < s.va + Math.Max(s.vsize, s.rawSize)) return rva - s.va + s.rawPtr;
        return -1;
    }

    static void Main(string[] args)
    {
        if (args.Length < 3) { Console.WriteLine("用法: DisAsm <dll> <rvaHex> <byteLen>"); return; }
        File = System.IO.File.ReadAllBytes(args[0]);
        long rva = Convert.ToInt64(args[1].Replace("0x", ""), 16);
        int len = int.Parse(args[2]);
        long baseRva = rva;

        var peOff = BitConverter.ToInt32(File, 0x3C);
        int numSec = BitConverter.ToUInt16(File, peOff + 6);
        int optSize = BitConverter.ToUInt16(File, peOff + 20);
        int secTable = peOff + 24 + optSize;
        for (int i = 0; i < numSec; i++)
        {
            int o = secTable + i * 40;
            string nm = System.Text.Encoding.ASCII.GetString(File, o, 8).TrimEnd('\0');
            Secs.Add((BitConverter.ToUInt32(File, o + 12), BitConverter.ToUInt32(File, o + 8),
                      BitConverter.ToUInt32(File, o + 20), BitConverter.ToUInt32(File, o + 16), nm));
        }
        ImageBase = BitConverter.ToInt64(File, peOff + 24 + 24);

        long off = RvaToOff(rva);
        var bytes = new byte[len];
        Array.Copy(File, off, bytes, 0, Math.Min(len, File.Length - off));

        var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes));
        decoder.IP = (ulong)(ImageBase + rva);
        var fmt = new MasmFormatter();
        long end = rva + len;
        string prevText = "";

        while (rva < end)
        {
            var instr = decoder.Decode();
            if (instr.Length == 0) break;
            var sb = new System.Text.StringBuilder();
            var sr = new StringWriter(sb);
            var outFmt = new StringOutput();
            fmt.Format(instr, outFmt);
            string text = outFmt.ToString();
            if (string.IsNullOrEmpty(text)) text = prevText;
            prevText = text;

            string extra = "";
            if (instr.IsIPRelativeMemoryOperand)
            {
                long m = (long)instr.IPRelativeMemoryAddress - ImageBase;
                extra += "   ; mem rva=0x" + m.ToString("X");
            }
            foreach (int i in new[] { 0, 1 })
            {
                var k = i == 0 ? instr.Op0Kind : instr.Op1Kind;
                if (k == OpKind.NearBranch64)
                {
                    long t = (long)(i == 0 ? instr.NearBranchTarget : 0);
                    if (i != 0) break;
                    extra += "   ; -> rva=0x" + (t - ImageBase).ToString("X");
                }
            }
            Console.WriteLine("0x" + rva.ToString("X") + ":  " + text + extra);
            rva = (long)instr.NextIP - ImageBase;
        }
    }
}
