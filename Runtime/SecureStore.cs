using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Cloudfort.Platform
{
    /// <summary>
    /// Credentials an app keeps on the device between sessions, written by the
    /// game server's own responses and read by the SDKs.
    ///
    /// The point is that a credential is not compiled into the build: the player
    /// authenticates, the server hands over what it hands over, and it stays
    /// here. An entry cannot be read on another device — the key is derived from
    /// this device and this install — and a tampered one is refused rather than
    /// trusted.
    ///
    /// This is a bar, not a vault. Code running inside the process can still ask
    /// for the value, which is why what goes in here is scoped and short-lived
    /// (a Top token speaks for one account) rather than a master key. Keeping
    /// the key itself out of reach of the process needs the platform keystore,
    /// and that needs a native plugin.
    /// </summary>
    public static class SecureStore
    {
        /// <summary>The Top session block the app server last sent.</summary>
        public const string TopSessionKey = "top.session";

        /// <summary>The credential the voice SDK connects with.</summary>
        public const string VoiceCredentialKey = "callum.api_key";

        /// <summary>The voice server that credential is valid against.</summary>
        public const string VoiceHostKey = "callum.host";

        private const string DirectoryName = "platform";
        private const int KeyIterations = 20000;

        // [magic 16][hmac 32][iv 16][ciphertext]. The signature comes before the
        // bytes it covers so that one hash spans a single contiguous region; a
        // mac sandwiched between iv and ciphertext gets authenticated against
        // whatever placeholder sat there when it was computed.
        private const int MagicLength = 16;
        private const int IvLength = 16;
        private const int MacLength = 32;
        private const int AesKeyLength = 32;
        private const int HmacKeyLength = 32;
        private const int PayloadStart = MagicLength + MacLength;

        private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("cloudfort.platform.v1");

        /// <summary>
        /// The stored value for this device, or false when nothing usable is
        /// there: no file, a file from another device, or one edited since.
        /// Anything unsealable is removed, so a corrupt entry never lingers.
        /// </summary>
        public static bool TryGet(string name, out string value)
        {
            value = null;

            var path = PathOf(name);
            if (!File.Exists(path)) return false;

            byte[] blob;
            try
            {
                blob = File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SecureStore] {name} could not be read: {e.Message}");
                return false;
            }

            try
            {
                value = Unseal(blob);
            }
            catch (CryptographicException e)
            {
                Debug.LogWarning($"[SecureStore] Discarding {name}: {e.Message}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SecureStore] Discarding {name}: {e.Message}");
            }

            if (value != null) return true;

            Remove(name);

            return false;
        }

        /// <summary>Store a value, or clear the entry when given null or empty.</summary>
        public static void Set(string name, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Remove(name);
                return;
            }

            try
            {
                Directory.CreateDirectory(StoreDirectory());
                File.WriteAllBytes(PathOf(name), Seal(value));
            }
            catch (Exception e)
            {
                // A credential that cannot be cached is one cold start away from
                // the server sending it again; never worth failing a save over.
                Debug.LogWarning($"[SecureStore] {name} could not be stored: {e.Message}");
            }
        }

        public static void Remove(string name)
        {
            try
            {
                if (File.Exists(PathOf(name))) File.Delete(PathOf(name));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SecureStore] {name} could not be removed: {e.Message}");
            }
        }

        // ═══════════════════════════════════════════════════════════
        //  Sealing
        // ═══════════════════════════════════════════════════════════

        private static byte[] Seal(string value)
        {
            var keys = Derive();
            var plain = Encoding.UTF8.GetBytes(value);

            using (var aes = Aes.Create())
            {
                aes.Key = Slice(keys, MagicLength, AesKeyLength);
                aes.GenerateIV();

                byte[] cipher;
                using (var encrypt = aes.CreateEncryptor())
                {
                    cipher = encrypt.TransformFinalBlock(plain, 0, plain.Length);
                }

                var blob = new byte[PayloadStart + IvLength + cipher.Length];
                Buffer.BlockCopy(keys, 0, blob, 0, MagicLength);
                Buffer.BlockCopy(aes.IV, 0, blob, PayloadStart, IvLength);
                Buffer.BlockCopy(cipher, 0, blob, PayloadStart + IvLength, cipher.Length);

                using (var hmac = new HMACSHA256(Slice(keys, MagicLength + AesKeyLength, HmacKeyLength)))
                {
                    var mac = hmac.ComputeHash(blob, PayloadStart, IvLength + cipher.Length);
                    Buffer.BlockCopy(mac, 0, blob, MagicLength, MacLength);
                }

                return blob;
            }
        }

        private static string Unseal(byte[] blob)
        {
            if (blob.Length < PayloadStart + IvLength) throw new CryptographicException("entry is truncated");

            var keys = Derive();
            if (!Matches(Slice(keys, 0, MagicLength), Slice(blob, 0, MagicLength)))
            {
                throw new CryptographicException("entry belongs to another device or install");
            }

            var cipherLength = blob.Length - PayloadStart - IvLength;
            using (var hmac = new HMACSHA256(Slice(keys, MagicLength + AesKeyLength, HmacKeyLength)))
            {
                var expected = hmac.ComputeHash(blob, PayloadStart, IvLength + cipherLength);
                if (!Matches(expected, Slice(blob, MagicLength, MacLength)))
                {
                    throw new CryptographicException("entry does not match its own signature");
                }
            }

            using (var aes = Aes.Create())
            {
                aes.Key = Slice(keys, MagicLength, AesKeyLength);
                aes.IV = Slice(blob, PayloadStart, IvLength);
                using (var decrypt = aes.CreateDecryptor())
                {
                    return Encoding.UTF8.GetString(
                        decrypt.TransformFinalBlock(blob, PayloadStart + IvLength, cipherLength));
                }
            }
        }

        private static byte[] derivedKeys;

        /// <summary>
        /// One device-bound, install-bound key stream: magic, aes key, hmac key.
        /// Derived and never stored, which is what makes a copied file useless.
        /// </summary>
        private static byte[] Derive()
        {
            // Nothing it depends on changes while the app runs, and deriving takes
            // long enough on a phone to drop a frame.
            if (derivedKeys != null) return derivedKeys;

            var seed = Encoding.UTF8.GetBytes(string.Join("|", new[]
            {
                SystemInfo.deviceUniqueIdentifier, Application.identifier, Application.productName
            }));

            using (var kdf = new Rfc2898DeriveBytes(seed, Purpose, KeyIterations))
            {
                return derivedKeys = kdf.GetBytes(MagicLength + AesKeyLength + HmacKeyLength);
            }
        }

        /// <summary>Constant-time compare, so a rejection is not a timing oracle.</summary>
        private static bool Matches(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;

            int diff = 0;
            for (int i = 0; i < left.Length; i++) diff |= left[i] ^ right[i];

            return diff == 0;
        }

        private static byte[] Slice(byte[] source, int offset, int length)
        {
            var slice = new byte[length];
            Buffer.BlockCopy(source, offset, slice, 0, length);
            return slice;
        }

        // ═══════════════════════════════════════════════════════════
        //  Naming
        // ═══════════════════════════════════════════════════════════

        private static string StoreDirectory()
        {
            return Path.Combine(Application.persistentDataPath, DirectoryName);
        }

        /// <summary>An entry name hashed to a file, so the file list says nothing.</summary>
        private static string PathOf(string name)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(name));
                return Path.Combine(StoreDirectory(), ToHex(hash).Substring(0, 32) + ".bin");
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var text = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                text[i * 2] = "0123456789abcdef"[(byte)(bytes[i] >> 4)];
                text[i * 2 + 1] = "0123456789abcdef"[(byte)(bytes[i] & 0xF)];
            }
            return new string(text);
        }
    }
}
