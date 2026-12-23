using System;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>
    /// 数据仓储特性
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class RepositoryAttribute: Attribute
    {
    }
}
