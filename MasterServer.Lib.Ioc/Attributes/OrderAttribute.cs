using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>
    /// 排序
    /// 在一组bean中的排序。体现在ResolveList的结果顺序上
    /// </summary>
    public class OrderAttribute : Attribute
    {
        public int Order { get; private set; }

        public OrderAttribute(int order)
        {
            this.Order = order;
        }
    }
}