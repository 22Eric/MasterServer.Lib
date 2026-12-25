using Autofac.Builder;
using MasterServer.Lib.Ioc.Attributes;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Ioc
{
    /// <summary>【高级】用于自定义 Autofac 注册的生命周期和顺序扩展。</summary>
    public static class ExtensionMethods
    {
        /// <summary>根据特性设置实例复用范围。</summary>
        /// <param name="reg">待配置的 Autofac 注册对象。</param>
        /// <param name="scope">生命周期特性，省略特性时传 null。</param>
        /// <returns>可继续配置的原注册对象。</returns>
        public static IRegistrationBuilder<object, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterProtoType(this IRegistrationBuilder<object, ConcreteReflectionActivatorData, SingleRegistrationStyle> reg,
            ScopedAttribute scope)
        {
            if (scope == null)
            {
                reg.InstancePerDependency();
                return reg;
            }

            switch (scope.ProtoType)
            {
                case ProtoTypes.Singleton:
                    reg.SingleInstance();
                    break;

                case ProtoTypes.Transient:
                    reg.InstancePerDependency();
                    break;

                case ProtoTypes.Scoped:
                    reg.InstancePerLifetimeScope();
                    break;

                default:
                    break;
            }
            return reg;
        }

        /// <summary>写入 ResolveList 使用的 Order 元数据。</summary>
        /// <param name="reg">待配置的 Autofac 注册对象。</param>
        /// <param name="orderAttr">排序特性，可为空。</param>
        /// <returns>可继续配置的原注册对象。</returns>
        public static IRegistrationBuilder<object, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterOrder(this IRegistrationBuilder<object, ConcreteReflectionActivatorData, SingleRegistrationStyle> reg,
            OrderAttribute orderAttr)
        {
            if (orderAttr == null)
            {
                reg.WithMetadata("Order", 0);
            }
            else
            {
                reg.WithMetadata("Order", orderAttr.Order);
            }

            return reg;
        }
    }
}