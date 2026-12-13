using System;
using System.Security.Cryptography;

namespace WebsiteQuanLiDienThoaiDiDong.Helpers
{
    public static class PasswordHasher
    {
        private const string Prefix = "v2";
        private const int Iterations = 100000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        // Định dạng: v2$<số vòng lặp>$<salt base64>$<hash base64>
        public static string Hash(string password)
        {
            var salt = new byte[SaltSize];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
            var hash = Pbkdf2(password ?? "", salt, Iterations);
            return Prefix + "$" + Iterations + "$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(hash);
        }

        public static bool Verify(string password, string stored)
        {
            if (password == null || string.IsNullOrEmpty(stored)) return false;

            // hash cũ: SHA-256 hex, không salt
            if (!stored.StartsWith(Prefix + "$"))
            {
                var cu = System.Text.Encoding.ASCII.GetBytes(SecurityHelper.Sha256(password));
                var luu = System.Text.Encoding.ASCII.GetBytes(stored.ToLowerInvariant());
                return FixedEquals(cu, luu);
            }

            var p = stored.Split('$');
            int iter;
            if (p.Length != 4 || !int.TryParse(p[1], out iter)) return false;
            try
            {
                var salt = Convert.FromBase64String(p[2]);
                var expected = Convert.FromBase64String(p[3]);
                return FixedEquals(Pbkdf2(password, salt, iter), expected);
            }
            catch (FormatException) { return false; }
        }

        // true nếu đang là hash SHA-256 cũ -> nên hash lại
        public static bool NeedsRehash(string stored)
        {
            return string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix + "$");
        }

        private static byte[] Pbkdf2(string password, byte[] salt, int iterations)
        {
            using (var kdf = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
                return kdf.GetBytes(HashSize);
        }

        // so sánh thời gian cố định, tránh timing attack
        private static bool FixedEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
