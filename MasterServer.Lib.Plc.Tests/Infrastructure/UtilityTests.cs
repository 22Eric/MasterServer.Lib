using System.Security.Cryptography;
using System.Text;
using MasterServer.Lib.Utils;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Infrastructure;

[TestClass]
public class UtilityTests
{
    [TestMethod]
    public void BCryptAcceptsExistingAndNewHashes()
    {
        // Synthetic test fixture generated with BCrypt.Net-Next 4.1.0.
        const string input = "fixture-温度-42";
        const string legacy = "$2a$04$s6n7UAz9C9SvPx/9u9rNi.INrNkRlYK28jTubx/FGCXlR5HHA.MRi";
        Assert.IsTrue(EncryptUtils.VerifyPassword(input, legacy));
        Assert.IsFalse(EncryptUtils.VerifyPassword(input + "x", legacy));
        var current = EncryptUtils.HashPassword(input, 4);
        Assert.IsTrue(EncryptUtils.VerifyPassword(input, current));
        Assert.IsFalse(EncryptUtils.VerifyPassword(input + "x", current));
    }

    [DataTestMethod]
    [DataRow("", "1234567890123456")]
    [DataRow("温度 25 °C 🔧", "123456789012345678901234")]
    [DataRow("abc", "12345678901234567890123456789012")]
    [DataRow("中文", "legacy-key")]
    public void AesGcmInteroperatesWithSystemLibrary(string text, string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key);
        if (bytes.Length is not (16 or 24 or 32)) bytes = SHA256.HashData(bytes);
        using var aes = new AesGcm(bytes, 16);
        var encoded = Convert.FromBase64String(EncryptUtils.AesGcmEncrypt(text, key));
        var plain = new byte[encoded.Length - 28];
        aes.Decrypt(encoded[..12], encoded[12..^16], encoded[^16..], plain);
        Assert.AreEqual(text, Encoding.UTF8.GetString(plain));

        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        aes.Encrypt(nonce, plain, cipher, tag);
        var payload = Convert.ToBase64String(nonce.Concat(cipher).Concat(tag).ToArray());
        Assert.AreEqual(text, EncryptUtils.AesGcmDecrypt(payload, key));
    }

    [TestMethod]
    public void AesGcmRejectsInvalidInputAndDoesNotReuseNonce()
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        var first = EncryptUtils.AesGcmEncrypt("hello", key);
        var second = EncryptUtils.AesGcmEncrypt("hello", key);
        Assert.AreNotEqual(first, second);
        var bytes = Convert.FromBase64String(first);
        bytes[^1] ^= 1;
        var error = Assert.ThrowsException<Exception>(() =>
            EncryptUtils.AesGcmDecrypt(Convert.ToBase64String(bytes), key));
        Assert.IsInstanceOfType<CryptographicException>(error.InnerException);
        Assert.ThrowsException<Exception>(() => EncryptUtils.AesGcmDecrypt(first, "wrong-key"));
        Assert.ThrowsException<Exception>(() => EncryptUtils.AesGcmDecrypt("AA==", key));
        Assert.ThrowsException<Exception>(() => EncryptUtils.AesGcmDecrypt("?", key));
    }

    [TestMethod]
    public void HybridEnvelopeRoundTripsAndPreservesTextKeyCompatibility()
    {
        var keys = EncryptUtils.GetRsaKeyPair();
        foreach (var text in new[] { "", "生产线一号", new string('x', 8192) })
        {
            var envelope = EncryptUtils.ComplexEncrypt(text, keys.PublicKey);
            Assert.AreEqual(text, EncryptUtils.ComplexDecrypt(envelope, keys.PrivateKey));
            var parts = envelope.Split('&');
            Assert.AreEqual(2, parts.Length);
            var key = EncryptUtils.RsaDecrypt(parts[0], keys.PrivateKey);
            Assert.AreEqual(32, Convert.FromBase64String(key).Length);
            Assert.AreEqual(text, EncryptUtils.AesGcmDecrypt(parts[1], key));
        }
        var legacy = EncryptUtils.RsaEncrypt("old text key", keys.PublicKey) + "&" +
            EncryptUtils.AesGcmEncrypt("旧数据", "old text key");
        Assert.AreEqual("旧数据", EncryptUtils.ComplexDecrypt(legacy, keys.PrivateKey));
        Assert.ThrowsException<Exception>(() => EncryptUtils.ComplexDecrypt("bad", keys.PrivateKey));
    }

    private enum ByteStatus : byte { [System.ComponentModel.Description("运行")] Active = 255 }
    private enum Signed : long { Negative = -7 }
    private enum TooLarge : ulong { Large = ulong.MaxValue }

    [TestMethod]
    public void EnumConversionChecksIntRangeAndPreservesDescriptions()
    {
        Assert.AreEqual(new KeyValuePair<int, string>(255, "运行"), EnumUtils.Parse<ByteStatus>().Single());
        Assert.AreEqual(-7, EnumUtils.Parse<Signed>().Single().Key);
        Assert.ThrowsException<OverflowException>(() => EnumUtils.Parse<TooLarge>());
    }

    [TestMethod]
    public void SetCopyPreservesTypeAndComparer()
    {
        var source = new Node { Names = new(StringComparer.OrdinalIgnoreCase) { "Name" } };
        var copy = new Node();
        ReflectionUtils.DeepCopyProperties(source, copy);
        Assert.AreNotSame(source.Names, copy.Names);
        Assert.IsTrue(copy.Names.Contains("name"));
    }

    [TestMethod]
    public void CopyClosesCyclesAgainstTheNewRoot()
    {
        var source = new Node();
        source.Parent = source;
        source.Children.Add(new Node { Parent = source });
        var copy = new Node();
        ReflectionUtils.DeepCopyProperties(source, copy);
        Assert.AreSame(copy, copy.Parent);
        Assert.AreSame(copy, copy.Children.Single()!.Parent);
    }

    [TestMethod]
    public void CopyPreservesArraysCollectionsAndAliases()
    {
        var child = new Node { Numbers = new[] { 1, 2 } };
        var source = new Node
        {
            Numbers = new[] { 3, 4 }, Children = new() { child, null },
            Grid = new[,] { { child, child } },
            ByName = new(StringComparer.OrdinalIgnoreCase) { ["Child"] = child }
        };
        var copy = new Node();
        ReflectionUtils.DeepCopyProperties(source, copy);
        Assert.AreNotSame(source.Numbers, copy.Numbers);
        CollectionAssert.AreEqual(source.Numbers, copy.Numbers);
        Assert.AreNotSame(child, copy.Children[0]);
        Assert.IsNull(copy.Children[1]);
        Assert.AreSame(copy.Children[0], copy.Grid[0, 0]);
        Assert.AreSame(copy.Children[0], copy.Grid[0, 1]);
        Assert.AreSame(copy.Children[0], copy.ByName["child"]);
        copy.Children[0]!.Numbers[1] = 8;
        Assert.AreEqual(2, child.Numbers[1]);
    }

    public sealed class Node
    {
        public int[] Numbers { get; set; } = Array.Empty<int>();
        public List<Node?> Children { get; set; } = new();
        public Node[,] Grid { get; set; } = new Node[0, 0];
        public Dictionary<string, Node> ByName { get; set; } = new();
        public HashSet<string> Names { get; set; } = new();
        public Node? Parent { get; set; }
        public string this[int i] => throw new InvalidOperationException();
    }
}
