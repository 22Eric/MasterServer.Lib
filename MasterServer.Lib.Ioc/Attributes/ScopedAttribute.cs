using System;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>
    /// 标记作用域生命周期的特性
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class ScopedAttribute : Attribute
    {
        private ProtoTypes _protoType;

        public ScopedAttribute(ProtoTypes protoType)
        {
            _protoType = protoType;
        }

        public ProtoTypes ProtoType => _protoType;
    }

    /// <summary>
    /// bean 的proto类型
    /// </summary>
    public enum ProtoTypes
    {
        /// <summary>
        /// 单例
        /// </summary>
        Singleton = 0,

        /// <summary>
        /// 线程内
        /// </summary>
        Scoped = 1,

        /// <summary>
        /// 瞬时.默认类型
        /// </summary>
        Transient = 2
    }
}