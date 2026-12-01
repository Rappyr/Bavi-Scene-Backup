using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BaviSceneBackup
{
    /// <summary>
    /// The SHA-256 of a file's content, as lowercase hex. A backup's name has its first 12 digits: enough to tell
    /// content its set already has (no copy is made) and a backup that no longer reads back as written.
    /// </summary>
    internal static class ContentHash
    {
        public static string Full(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(bytes));
        }

        /// <summary>The hash of everything the stream gives, read in pieces: a large file is never held whole for it.</summary>
        public static string Full(Stream stream)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(stream));
        }

        static string Hex(byte[] hash)
        {
            var text = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) text.Append(b.ToString("x2"));
            return text.ToString();
        }

        public static string Short(string full) => full.Substring(0, BackupName.HashLength);
    }
}
