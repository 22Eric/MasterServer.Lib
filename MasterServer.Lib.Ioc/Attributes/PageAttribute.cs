using System;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>标记按具体类型注册的页面，扫描时启用属性注入。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class PageAttribute : Attribute
    {
    }
}
