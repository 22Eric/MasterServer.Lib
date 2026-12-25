using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc
{
    /// <summary>一次数组变化的全量数据及发生变化的元素。</summary>
    /// <typeparam name="T">数组元素的类型。</typeparam>
    public class ArrayChangeInfo<T>
    {
        /// <summary>变化元素的索引列表，索引从零开始。</summary>
        public List<int> ChangedIndexes { get; set; } = new List<int>();

        /// <summary>各变化项的新值，与 ChangedIndexes 顺序一致。</summary>
        public List<T> ChangedValues { get; set; } = new List<T>();

        /// <summary>各变化项的旧值，与 ChangedIndexes 顺序一致。</summary>
        public List<T> OldValues { get; set; } = new List<T>();

        /// <summary>本轮完整数组，请勿在回调中修改。</summary>
        public T[] NewArray { get; set; }

        /// <summary>变化时间，默认取本机当前时间。</summary>
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>是否有元素发生变化。</summary>
        public bool HasChanges => ChangedIndexes.Count > 0;

        /// <summary>发生变化的元素数量。</summary>
        public int ChangeCount => ChangedIndexes.Count;
    }
}