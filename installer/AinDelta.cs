using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace RanceQuestSaveHelper
{
    internal static class AinDelta
    {
        public const string OriginalHash = "E82E1196E5635D1820B8B27977E9B78D257590022703F1494E28D0B02C6AC0A3";
        private const int MaxAinSize = 64 * 1024 * 1024;

        public static string Hash(byte[] data)
        {
            using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "");
        }

        public static byte[] Apply(byte[] original, Stream delta)
        {
            if (Hash(original) != OriginalHash)
                throw new IOException("原版 AIN 校验失败。");
            byte[] source = Unpack(original);
            using (var reader = new BinaryReader(delta))
            using (var output = new MemoryStream())
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RQD1")
                    throw new IOException("补丁文件格式无效。");
                int targetLength = reader.ReadInt32();
                if (targetLength < 1 || targetLength > MaxAinSize || reader.ReadInt32() != source.Length)
                    throw new IOException("补丁和游戏版本不匹配。");
                byte[] expected = reader.ReadBytes(32);
                while (output.Length < targetLength)
                {
                    byte operation = reader.ReadByte();
                    int argument = reader.ReadInt32();
                    int length;
                    if (operation == 0)
                    {
                        length = reader.ReadInt32();
                        if (argument < 0 || length < 1 || argument > source.Length - length || length > targetLength - output.Length)
                            throw new IOException("补丁复制范围无效。");
                        output.Write(source, argument, length);
                    }
                    else if (operation == 1)
                    {
                        length = argument;
                        if (length < 1 || length > targetLength - output.Length)
                            throw new IOException("补丁数据长度无效。");
                        byte[] literal = reader.ReadBytes(length);
                        if (literal.Length != length) throw new EndOfStreamException();
                        output.Write(literal, 0, length);
                    }
                    else throw new IOException("补丁指令无效。");
                }
                byte[] result = output.ToArray();
                using (var hash = SHA256.Create())
                    if (reader.BaseStream.ReadByte() != -1 || !expected.SequenceEqual(hash.ComputeHash(result)))
                        throw new IOException("补丁结果校验失败。");
                byte[] packaged = Pack(original, result);
                if (!Unpack(packaged).SequenceEqual(result)) throw new IOException("补丁封装校验失败。");
                return packaged;
            }
        }

        private static byte[] Unpack(byte[] container)
        {
            if (container.Length < 22 || Encoding.ASCII.GetString(container, 0, 4) != "AI2\0" ||
                BitConverter.ToInt32(container, 12) != container.Length - 16 ||
                (container[16] & 15) != 8 || ((container[16] << 8) | container[17]) % 31 != 0 ||
                (container[17] & 32) != 0) throw new IOException("AIN 封装格式无效。");
            int length = BitConverter.ToInt32(container, 8);
            if (length < 1 || length > MaxAinSize) throw new IOException("AIN 长度无效。");
            byte[] result = new byte[length];
            using (var body = new MemoryStream(container, 18, container.Length - 22))
            using (var inflater = new DeflateStream(body, CompressionMode.Decompress))
            {
                int position = 0;
                while (position < result.Length)
                {
                    int count = inflater.Read(result, position, result.Length - position);
                    if (count == 0) throw new EndOfStreamException();
                    position += count;
                }
                if (inflater.ReadByte() != -1) throw new IOException("AIN 解压长度不符。");
            }
            uint recorded = 0;
            for (int i = container.Length - 4; i < container.Length; i++) recorded = (recorded << 8) | container[i];
            if (Adler32(result) != recorded) throw new IOException("AIN 数据校验失败。");
            return result;
        }

        private static byte[] Pack(byte[] original, byte[] content)
        {
            using (var result = new MemoryStream())
            {
                result.Write(original, 0, 8);
                result.Write(BitConverter.GetBytes(content.Length), 0, 4);
                result.Write(new byte[4], 0, 4);
                result.WriteByte(0x78);
                result.WriteByte(0x9C);
                using (var compressor = new DeflateStream(result, CompressionLevel.Optimal, true))
                    compressor.Write(content, 0, content.Length);
                uint checksum = Adler32(content);
                for (int shift = 24; shift >= 0; shift -= 8) result.WriteByte((byte)(checksum >> shift));
                result.Position = 12;
                result.Write(BitConverter.GetBytes((int)result.Length - 16), 0, 4);
                return result.ToArray();
            }
        }

        private static uint Adler32(byte[] data)
        {
            uint first = 1, second = 0;
            foreach (byte value in data)
            {
                first = (first + value) % 65521;
                second = (second + first) % 65521;
            }
            return (second << 16) | first;
        }
    }
}
