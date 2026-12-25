using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Ioc.Attributes
{
    /// <summary>指定 ResolveList 返回服务时的排序权重，数值小的在前。</summary>
    public class OrderAttribute : Attribute
    {
        /// <summary>服务排序权重，未标记时按零处理。</summary>
        public int Order { get; private set; }

        /// <summary>为服务指定列表排序权重。</summary>
        /// <param name="order">排序权重，未设置时按零处理。</param>
        public OrderAttribute(int order)
        {
            this.Order = order;
        }
    }
}