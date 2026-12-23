using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc
{
    /// <summary>
    /// 数组变化信息
    /// </summary>
    /// <typeparam name="T">数组元素类型</typeparam>
    public class ArrayChangeInfo<T>
    {
        /// <summary>
        /// 变化的索引列表
        /// </summary>
        public List<int> ChangedIndexes { get; set; } = new List<int>();

        /// <summary>
        /// 变化的值列表（与ChangedIndexes对应）
        /// </summary>
        public List<T> ChangedValues { get; set; } = new List<T>();

        /// <summary>
        /// 变化前的值列表（与ChangedIndexes对应）
        /// </summary>
        public List<T> OldValues { get; set; } = new List<T>();

        /// <summary>
        /// 完整的新数组
        /// </summary>
        public T[] NewArray { get; set; }

        /// <summary>
        /// 变化时间戳
        /// </summary>
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>
        /// 是否有变化
        /// </summary>
        public bool HasChanges => ChangedIndexes.Count > 0;

        /// <summary>
        /// 变化的元素数量
        /// </summary>
        public int ChangeCount => ChangedIndexes.Count;
    }
}