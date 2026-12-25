# MasterServer.Lib.Utils

**序列化、对象复制、结果模型与加密工具 · 2.1.1 · .NET Standard 2.1**

**2.1.2 候选版（尚未发布）**　随包提供中文 XML 智能提示，保留原有调用方式。下文安装命令仍使用已发布的 2.1.1。

用 `ResultInfo<T>.IsSuccess` 判断操作结果，失败也可能携带 `Data`。保存密码时用 `HashPassword`，校验时用 `VerifyPassword`。旧的 `ComputeMD5` 只保留兼容用途。

适合在配置读写、界面选项、结果返回等场景中独立使用。依赖 Newtonsoft.Json 13.0.4 和 BCrypt.Net-Next 4.2.1。宿主需支持 .NET Standard 2.1。

## 安装

以下示例使用 .NET 8 SDK 和控制台模板的隐式 using。已有项目可跳过前两条命令。

```bash
dotnet new console -n UtilsDemo -f net8.0
cd UtilsDemo
dotnet add package MasterServer.Lib.Utils --version 2.1.1
```

## 第一次运行

用下面的内容替换 `Program.cs`，执行 `dotnet run`。示例模拟保存设备配置、从文件内容恢复配置、创建独立的编辑副本并返回校验结果。

```csharp
using System.ComponentModel;
using MasterServer.Lib.Utils;

var source = new Station { Name = "A01", Points = new() { "Speed" } };
var json = Serializer.ToJson(source);
var restored = Serializer.FromJson<Station>(json);
var xml = Serializer.ToXml(restored);
var loaded = Serializer.FromXml<Station>(xml);

var draft = new Station();
ReflectionUtils.DeepCopyProperties(loaded, draft);
draft.Points.Add("Count");
Console.WriteLine($"{loaded.Name} 原始 {loaded.Points.Count}，编辑后 {draft.Points.Count}");

foreach (var option in EnumUtils.Parse<Mode>())
    Console.WriteLine($"{option.Key} = {option.Value}");

var result = draft.Points.Count > 0
    ? ResultInfo<int>.Success(draft.Points.Count, "点位有效")
    : ResultInfo<int>.Error("没有点位");
Console.WriteLine(result.IsSuccess ? $"{result.Message}，共 {result.Data} 个" : result.Message);

public sealed class Station
{
    public string Name { get; set; } = "";
    public List<string> Points { get; set; } = new();
}

public enum Mode
{
    [Description("手动")] Manual = 0,
    [Description("自动")] Auto = 1
}
```

应看到 `A01 原始 1，编辑后 2`、两个模式选项和 `点位有效，共 2 个`。若需写入文件，可用 `File.WriteAllText("station.xml", xml)`，下次通过 `File.ReadAllText` 取回字符串。

## 各方法的边界

| 用途 | 注意事项 |
| --- | --- |
| `Serializer.ToJson / FromJson<T>` | 写入时忽略循环引用，读回后无法依靠 JSON 恢复被忽略的引用 |
| `Serializer.ToXml / FromXml<T>` | 使用 XmlSerializer，模型应公开并可无参构造。含派生类型时把配置好额外类型的同一个序列化器作为第二个参数传入 |
| `ReflectionUtils.DeepCopyProperties` | 传入已创建的目标对象。按名称复制公开可读到公开可写的同类型或赋值兼容属性，跳过索引器和字段 |
| `EnumUtils.Parse<T>()` | 返回整数与显示文本的键值对列表。优先采用 Description，缺省时用枚举成员名。值超出 Int32 范围会抛异常 |
| `ResultInfo` 和 `ResultInfo<T>` | 无数据时用 `ResultInfo.Success()` 或 `ResultInfo.Error(message)`。有数据时先判断 `IsSuccess` 再取 `Data` |

复制支持常见数组、列表、字典和集合，保留引用对象之间的共享关系与循环。嵌套引用类型通常需要公开无参构造函数，集合需要能逐项添加。值类型按值复制，结构体内部的引用仍可能共享。请在业务层处理格式错误和不支持的类型。

## 密码校验与文本往返

下面是独立的第二个 `Program.cs`，可整体替换第一个示例。只输出校验结果。运行时支持 AES-GCM 时，第二行也应输出 True。

```csharp
using MasterServer.Lib.Utils;
using System.Security.Cryptography;

var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
var hash = EncryptUtils.HashPassword(password);
Console.WriteLine(EncryptUtils.VerifyPassword(password, hash));

if (AesGcm.IsSupported)
{
    var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    var encrypted = EncryptUtils.AesGcmEncrypt("设备 A01", key);
    var restored = EncryptUtils.AesGcmDecrypt(encrypted, key);
    Console.WriteLine(restored == "设备 A01");
}
```

- `HashPassword` 使用 BCrypt，默认 `workFactor` 为 12。保存返回的哈希字符串，登录时用 `VerifyPassword(输入密码, 已保存哈希)`。`ComputeMD5` 仅保留兼容用途。
- 示例每次运行都生成临时密钥。若要跨进程解密，应由应用妥善保存并重新加载原密钥，避免写入日志。AES-GCM 接受非空密钥字符串，UTF-8 长度为 16、24、32 字节时直接使用，其余长度由库做 SHA-256 转换。密文为随机数、密文内容和认证标签拼接后的 Base64。解密失败会抛出异常。
- `GetRsaKeyPair()` 返回 XML 公钥 `PublicKey` 和经 Base64 编码的 XML 私钥 `PrivateKey`。短文本可用 `RsaEncrypt(text, keys.PublicKey)` 和 `RsaDecrypt(cipher, keys.PrivateKey)`。较长文本可用 `ComplexEncrypt` 与 `ComplexDecrypt`，传参顺序相同。成对使用同一组 API，保存完整密文。
- `EncryptUtils.ToBase64` 和 `FromBase64` 只做可逆编码，内容仍须按原数据的敏感程度处理。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.1.1](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.1/ContactOwners)
