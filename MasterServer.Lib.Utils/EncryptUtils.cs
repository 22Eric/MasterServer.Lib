using System;
using System.Security.Cryptography;
using System.Text;

namespace MasterServer.Lib.Utils
{
    public class EncryptUtils
    {
        /// <summary>
        /// 计算出MD5字符串（仅用于兼容老系统，不推荐用于安全用途）
        /// </summary>
        /// <param name="input"></param>
        /// <returns></returns>
        [Obsolete("ComputeMD5 仅用于兼容旧逻辑，不推荐用于密码或安全认证", false)]
        public static string ComputeMD5(string input)
        {
            using var md5Hash = MD5.Create();
            byte[] buffer = md5Hash.ComputeHash(Encoding.UTF8.GetBytes(input));

            var sBuilder = new StringBuilder();

            for (int i = 0; i < buffer.Length; i++)
            {
                sBuilder.Append(buffer[i].ToString("x2"));
            }

            return sBuilder.ToString();
        }

        /// <summary>
        /// 生成密码哈希（BCrypt）
        /// </summary>
        /// <param name="password">明文密码</param>
        /// <param name="workFactor">计算成本（默认 12）</param>
        /// <returns>BCrypt哈希字符串</returns>
        public static string HashPassword(string password, int workFactor = 12)
        {
            if (string.IsNullOrWhiteSpace(password))
                throw new ArgumentException("密码不能为空", nameof(password));

            return BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(workFactor));
        }

        /// <summary>
        /// 验证已存储 BCrypt 哈希密码
        /// </summary>
        /// <param name="password">明文密码</param>
        /// <param name="hashedPassword">数据库中存储的 Bcrypt 哈希</param>
        /// <returns>是否匹配</returns>
        public static bool VerifyPassword(string password, string hashedPassword)
        {
            if (string.IsNullOrWhiteSpace(password))
                throw new ArgumentException("密码不能为空", nameof(password));
            if (string.IsNullOrWhiteSpace(hashedPassword))
                throw new ArgumentException("哈希密码不能为空", nameof(hashedPassword));

            return BCrypt.Net.BCrypt.Verify(password, hashedPassword);
        }

        #region base64

        /// <summary>
        /// base64编码。不是加密算法，不能提供安全保护，仅用于数据编码和传输。
        /// </summary>
        /// <param name="input"></param>
        /// <returns></returns>
        public static string ToBase64(string input)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(input);
            string base64 = Convert.ToBase64String(bytes, Base64FormattingOptions.None);
            return base64;
        }

        /// <summary>
        /// base64解码。不是解密算法，不能提供安全保护，仅用于数据解码和传输。
        /// </summary>
        /// <param name="input"></param>
        /// <returns></returns>
        public static string FromBase64(string input)
        {
            byte[] bytes = Convert.FromBase64String(input);
            string rawStr = System.Text.Encoding.UTF8.GetString(bytes);
            return rawStr;
        }

        #endregion base64

        #region AES-GCM加解密（推荐使用）。适合于本地数据的加解密。

        private static byte[] GetAesKey(string key)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("密钥不能为空。", nameof(key));
            var bytes = Encoding.UTF8.GetBytes(key);
            if (bytes.Length == 16 || bytes.Length == 24 || bytes.Length == 32) return bytes;
            // 保留已有的文本密钥转换规则。
            using var hash = SHA256.Create();
            return hash.ComputeHash(bytes);
        }

        /// <summary>
        /// AES-GCM 加密（推荐用于数据保密）
        /// </summary>
        /// <param name="plaintext">待加密文本</param>
        /// <param name="key">加密密钥（16/24/32字节）</param>
        /// <returns>Base64编码的密文，格式：Base64(nonce + ciphertext + tag)</returns>
        public static string AesGcmEncrypt(string plaintext, string key)
        {
            try
            {
                byte[] keyBytes = GetAesKey(key);

                byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
                byte[] nonce = new byte[12]; // GCM标准长度
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(nonce);
                }

                using (var cipher = new AesGcm(keyBytes))
                {
                    byte[] ciphertext = new byte[plainBytes.Length];
                    byte[] tag = new byte[16];
                    cipher.Encrypt(nonce: nonce, plaintext: plainBytes, ciphertext: ciphertext,
                        tag: tag, associatedData: null);

                    // 组合：nonce + ciphertext + tag
                    byte[] result = new byte[nonce.Length + ciphertext.Length + tag.Length];
                    Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
                    Buffer.BlockCopy(ciphertext, 0, result, nonce.Length, ciphertext.Length);
                    Buffer.BlockCopy(tag, 0, result, nonce.Length + ciphertext.Length, tag.Length);

                    return Convert.ToBase64String(result);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"AES-GCM加密失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// AES-GCM 解密（推荐用于数据保密）
        /// </summary>
        /// <param name="ciphertext">Base64编码的密文</param>
        /// <param name="key">解密密钥</param>
        /// <returns>解密后的文本</returns>
        public static string AesGcmDecrypt(string ciphertext, string key)
        {
            try
            {
                byte[] keyBytes = GetAesKey(key);

                byte[] encryptedData = Convert.FromBase64String(ciphertext);
                const int nonceLength = 12;
                const int tagLength = 16;
                if (encryptedData.Length < nonceLength + tagLength)
                    throw new FormatException("AES-GCM 密文缺少随机数或认证标签。");

                byte[] nonce = new byte[nonceLength];
                byte[] ciphertextBytes = new byte[encryptedData.Length - nonceLength - tagLength];
                byte[] tag = new byte[tagLength];

                Buffer.BlockCopy(encryptedData, 0, nonce, 0, nonceLength);
                Buffer.BlockCopy(encryptedData, nonceLength, ciphertextBytes, 0, ciphertextBytes.Length);
                Buffer.BlockCopy(encryptedData, nonceLength + ciphertextBytes.Length, tag, 0, tagLength);

                using (var cipher = new AesGcm(keyBytes))
                {
                    byte[] plainBytes = new byte[ciphertextBytes.Length];
                    cipher.Decrypt(nonce: nonce, ciphertext: ciphertextBytes, tag: tag,
                        plaintext: plainBytes, associatedData: null);
                    return Encoding.UTF8.GetString(plainBytes);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"AES-GCM解密失败: {ex.Message}", ex);
            }
        }

        #endregion AES-GCM加解密（推荐使用）。适合于本地数据的加解密。

        #region RSA加解密算法。混合加密更常见

        /// <summary>
        /// 获取公钥/私钥
        /// 每次生成的公钥和私钥都不一样
        /// </summary>
        /// <returns>Encrypt   Decrypt</returns>
        public static KeyModel GetRsaKeyPair()
        {
            using var rsa = RSA.Create();
            rsa.KeySize = 2048;
            return new KeyModel(rsa.ToXmlString(false), ToBase64(rsa.ToXmlString(true)));
        }

        /// <summary>
        /// RSA加密（使用OAEP安全填充）
        /// </summary>
        /// <param name="encryptText">待加密文本</param>
        /// <param name="encryptKey">加密key（公钥XML格式）</param>
        /// <returns>加密后字符</returns>
        public static string RsaEncrypt(string encryptText, string encryptKey)
        {
            try
            {
                using (RSA rsa = RSA.Create())
                {
                    rsa.FromXmlString(encryptKey);
                    byte[] dataToEncrypt = Encoding.UTF8.GetBytes(encryptText);
                    // 使用 OAEP with SHA256（比 PKCS#1 v1.5 更安全）
                    byte[] resultBytes = rsa.Encrypt(dataToEncrypt, RSAEncryptionPadding.OaepSHA256);
                    return Convert.ToBase64String(resultBytes);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"RSA加密失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// RSA解密（使用OAEP安全填充）
        /// </summary>
        /// <param name="decryptText">待解密文本</param>
        /// <param name="decryptKey">解密key（私钥XML格式，Base64编码）</param>
        /// <returns>解密后字符</returns>
        public static string RsaDecrypt(string decryptText, string decryptKey)
        {
            try
            {
                byte[] dataToDecrypt = Convert.FromBase64String(decryptText);
                string privateKey = FromBase64(decryptKey);

                using (RSA rsa = RSA.Create())
                {
                    rsa.FromXmlString(privateKey);
                    // 使用 OAEP with SHA256（与加密方式对应）
                    byte[] resultBytes = rsa.Decrypt(dataToDecrypt, RSAEncryptionPadding.OaepSHA256);
                    return Encoding.UTF8.GetString(resultBytes);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"RSA解密失败: {ex.Message}", ex);
            }
        }

        #endregion RSA加解密算法。混合加密更常见

        #region 混合加解密。 适用于多个设备之间安全地传输数据，结合了对称加密的效率和非对称加密的安全性。

        /// <summary>
        /// 混合加密（推荐：AES-GCM + RSA-OAEP）
        /// 使用随机的对称密钥加密大数据，再用公钥加密对称密钥
        /// </summary>
        /// <param name="text">待加密文本</param>
        /// <param name="publicKey">RSA公钥</param>
        /// <returns>格式：Base64(RSA加密的AES密钥)&Base64(AES-GCM密文)</returns>
        public static string ComplexEncrypt(string text, string publicKey)
        {
            try
            {
                // 生成随机AES密钥（32字节 = 256bit）
                byte[] aesKey = new byte[32];
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(aesKey);
                }
                // 两端沿用文本密钥接口，使用可逆编码传递随机字节。
                string aesKeyStr = Convert.ToBase64String(aesKey);

                // 用AES-GCM加密数据
                string encryptedText = AesGcmEncrypt(text, aesKeyStr);

                // 用RSA公钥加密AES密钥
                string encryptedAesKey = RsaEncrypt(aesKeyStr, publicKey);

                // 组合：加密的AES密钥 & AES加密后的数据
                return $"{encryptedAesKey}&{encryptedText}";
            }
            catch (Exception ex)
            {
                throw new Exception($"混合加密失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 混合方式解密（推荐：RSA-OAEP + AES-GCM）
        /// </summary>
        /// <param name="encrypted">格式：Base64(RSA加密的AES密钥)&Base64(AES-GCM密文)</param>
        /// <param name="privateKey">RSA私钥（Base64编码）</param>
        /// <returns>解密后文本</returns>
        public static string ComplexDecrypt(string encrypted, string privateKey)
        {
            try
            {
                int separatorIndex = encrypted.IndexOf('&');
                if (separatorIndex <= 0 || separatorIndex == encrypted.Length - 1 ||
                    separatorIndex != encrypted.LastIndexOf('&'))
                    throw new ArgumentException("密文格式错误，应包含 & 分隔符");

                string encryptedAesKey = encrypted.Substring(0, separatorIndex);
                string encryptedText = encrypted.Substring(separatorIndex + 1);

                // 用RSA私钥解密AES密钥
                string aesKeyStr = RsaDecrypt(encryptedAesKey, privateKey);

                // 用AES密钥解密数据
                string text = AesGcmDecrypt(encryptedText, aesKeyStr);

                return text;
            }
            catch (Exception ex)
            {
                throw new Exception($"混合解密失败: {ex.Message}", ex);
            }
        }

        #endregion 混合加解密。 适用于多个设备之间安全地传输数据，结合了对称加密的效率和非对称加密的安全性。
    }

    /// <summary>
    /// 密钥类
    /// </summary>
    public class KeyModel
    {
        /// <summary>
        /// 公有Key---加密key
        /// </summary>
        public string PublicKey { get; set; }

        /// <summary>
        /// 私有Key--可以加密也可以解密
        /// </summary>
        public string PrivateKey { get; set; }

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="publicKey">共有key</param>
        /// <param name="privateKey">私有key</param>
        public KeyModel(string publicKey, string privateKey)
        {
            this.PublicKey = publicKey;
            this.PrivateKey = privateKey;
        }
    }
}