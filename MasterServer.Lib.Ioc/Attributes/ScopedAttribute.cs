using System;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>指定扫描注册的服务生命周期，未标记时采用瞬时生命周期。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class ScopedAttribute : Attribute
    {
        private ProtoTypes _protoType;

        /// <summary>为被标记的类设置实例复用方式。</summary>
        /// <param name="protoType">服务实例的复用范围。</param>
        public ScopedAttribute(ProtoTypes protoType)
        {
            _protoType = protoType;
        }

        /// <summary>扫描注册时应用的生命周期。</summary>
        public ProtoTypes ProtoType => _protoType;
    }

    /// <summary>服务实例的复用范围。</summary>
    public enum ProtoTypes
    {
        /// <summary>整个容器共享一个实例。</summary>
        Singleton = 0,

        /// <summary>每个 Autofac 生命周期作用域共享一个实例。</summary>
        Scoped = 1,

        /// <summary>每次解析都创建新实例，未指定生命周期时采用此项。</summary>
        Transient = 2
    }
}