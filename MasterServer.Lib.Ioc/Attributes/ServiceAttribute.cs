using System;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>标记服务类，扫描时注册自身和实现的接口。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class ServiceAttribute : Attribute
    {
    }
}