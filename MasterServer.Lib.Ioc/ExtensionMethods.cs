using Autofac.Builder;
using MasterServer.Lib.Ioc.Attributes;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Ioc
{
    public static class ExtensionMethods
    {
        /// <summary>
        /// 注册生命周期
        /// </summary>
        /// <param name="reg"></param>
        /// <param name="scope"></param>
        /// <returns></returns>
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