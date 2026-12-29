using System;
using System.Text;

namespace PlayniteHome
{
    // AVIF speichert die Transparenz als zweites Graustufenbild in derselben Datei.
    // Der Windows-Decoder liefert nur das Farbbild. Deshalb wird in einer Kopie der
    // Datei das Alphabild zum Hauptbild erklaert und getrennt geladen.
    internal static class AvifContainer
    {
        public static byte[] AlphaAsPrimary(byte[] data)
        {
            if (Encoding.ASCII.GetString(data).IndexOf("auxiliary:alpha", StringComparison.Ordinal) < 0 &&
                Encoding.ASCII.GetString(data).IndexOf("auxid:1", StringComparison.Ordinal) < 0)
            {
                return null;
            }

            int meta, metaEnd;
            if (!Find(data, 0, data.Length, "meta", out meta, out metaEnd))
            {
                return null;
            }

            int pitm, pitmEnd, iref, irefEnd;
            if (!Find(data, meta + 4, metaEnd, "pitm", out pitm, out pitmEnd) ||
                !Find(data, meta + 4, metaEnd, "iref", out iref, out irefEnd))
            {
                return null;
            }

            var pitmSize = data[pitm] == 0 ? 2 : 4;
            var primary = Number(data, pitm + 4, pitmSize);
            var idSize = data[iref] == 0 ? 2 : 4;

            var position = iref + 4;
            while (position + 8 <= irefEnd)
            {
                var size = (int)Number(data, position, 4);
                if (size < 8 || position + size > irefEnd)
                {
                    break;
                }

                if (Name(data, position + 4) == "auxl")
                {
                    var from = Number(data, position + 8, idSize);
                    var count = (int)Number(data, position + 8 + idSize, 2);
                    for (var i = 0; i < count; i++)
                    {
                        if (Number(data, position + 10 + idSize + i * idSize, idSize) != primary)
                        {
                            continue;
                        }

                        var copy = (byte[])data.Clone();
                        for (var b = 0; b < pitmSize; b++)
                        {
                            copy[pitm + 4 + b] = (byte)(from >> (8 * (pitmSize - 1 - b)));
                        }

                        // Verweis stilllegen, sonst waere das Bild sein eigener Zusatz
                        Encoding.ASCII.GetBytes("free").CopyTo(copy, position + 4);
                        return copy;
                    }
                }

                position += size;
            }

            return null;
        }

        // Inhalt des ersten Kastens mit diesem Namen: Anfang und Ende
        private static bool Find(byte[] data, int position, int end, string name, out int start, out int stop)
        {
            while (position + 8 <= end)
            {
                var size = (long)Number(data, position, 4);
                if (size == 0)
                {
                    size = end - position;
                }

                if (size < 8 || position + size > end)
                {
                    break;
                }

                if (Name(data, position + 4) == name)
                {
                    start = position + 8;
                    stop = position + (int)size;
                    return true;
                }

                position += (int)size;
            }

            start = 0;
            stop = 0;
            return false;
        }

        private static string Name(byte[] data, int position)
        {
            return Encoding.ASCII.GetString(data, position, 4);
        }

        private static long Number(byte[] data, int position, int length)
        {
            long value = 0;
            for (var i = 0; i < length; i++)
            {
                value = (value << 8) | data[position + i];
            }

            return value;
        }
    }
}
