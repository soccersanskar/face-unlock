using System.Buffers.Binary;

namespace FaceUnlock.Notch;

/// <summary>Makes a sound file softer. Windows can't play a notification any softer than its file is.</summary>
static class Louder
{
    /// <summary>How much of the sound is left at this many percent. Ears hear half as loud at about a quarter.</summary>
    public static double Part(int percent) => Math.Pow(Math.Clamp(percent, 0, 100) / 100.0, 2);

    /// <summary>The same file with every sample at this many percent. Only for sound of 16 bits; anything else stays as it is.</summary>
    public static byte[] At(byte[] wav, int percent)
    {
        var made = (byte[])wav.Clone();
        double part = Part(percent);
        for (int at = 12, bits = 0; at + 8 <= made.Length;)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(made.AsSpan(at + 4)), from = at + 8;
            if (size < 0) break;
            if (made.AsSpan(at, 4).SequenceEqual("fmt "u8) && from + 16 <= made.Length) bits = BinaryPrimitives.ReadInt16LittleEndian(made.AsSpan(from + 14));
            if (made.AsSpan(at, 4).SequenceEqual("data"u8) && bits == 16)
                for (int i = from; i + 1 < Math.Min(made.Length, from + size); i += 2)
                    BinaryPrimitives.WriteInt16LittleEndian(made.AsSpan(i), (short)Math.Round(BinaryPrimitives.ReadInt16LittleEndian(made.AsSpan(i)) * part));
            at = from + size + (size & 1);
        }
        return made;
    }
}
