using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MasterServer.Lib.Utils
{
    /// <summary>通过反射复制对象属性和查询元素类型。</summary>
    public class ReflectionUtils
    {
        /// <summary>将源对象的可复制属性深拷贝到已有目标对象。请使用具有兼容属性的类型。</summary>
        /// <param name="source">要复制属性的源对象。</param>
        /// <param name="target">接收属性值的已有对象。</param>
        public static void DeepCopyProperties(object source, object target)
        {
            if (source == null || target == null || ReferenceEquals(source, target)) return;
            var copies = new Dictionary<object, object>(new IdentityComparer()) { [source] = target };
            CopyProperties(source, target, copies);
        }

        private static void CopyProperties(object source, object target, Dictionary<object, object> copies)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            foreach (var property in source.GetType().GetProperties(flags))
            {
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0) continue;
                var destination = target.GetType().GetProperty(property.Name, flags);
                if (destination?.SetMethod?.IsPublic != true || destination.GetIndexParameters().Length != 0) continue;

                destination.SetValue(target, Copy(property.GetValue(source), copies));
            }
        }

        private static object Copy(object source, Dictionary<object, object> copies)
        {
            if (source == null || source is string || source.GetType().IsValueType) return source;
            if (copies.TryGetValue(source, out var existing)) return existing;
            if (source is Array array)
            {
                var result = (Array)array.Clone();
                copies.Add(source, result);
                if (!array.GetType().GetElementType().IsValueType)
                    CopyDimension(array, result, new int[array.Rank], 0, copies);
                return result;
            }

            var type = source.GetType();
            var target = CreateInstance(source, type);
            copies.Add(source, target);
            if (source is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                    ((IDictionary)target).Add(Copy(entry.Key, copies), Copy(entry.Value, copies));
            }
            else if (source is IList list)
            {
                foreach (var item in list) ((IList)target).Add(Copy(item, copies));
            }
            else if (source is IEnumerable items)
            {
                var collection = type.GetInterfaces().FirstOrDefault(i =>
                    i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICollection<>));
                if (collection == null)
                    throw new NotSupportedException($"集合 {type} 不支持逐项添加。");
                var add = collection.GetMethod("Add");
                foreach (var item in items) add.Invoke(target, new[] { Copy(item, copies) });
            }
            else CopyProperties(source, target, copies);
            return target;
        }

        private static object CreateInstance(object source, Type type)
        {
            if (source is IEnumerable)
            {
                var comparer = type.GetProperty("Comparer", BindingFlags.Public | BindingFlags.Instance);
                var constructor = comparer == null ? null : type.GetConstructor(new[] { comparer.PropertyType });
                if (constructor != null) return constructor.Invoke(new[] { comparer.GetValue(source) });
            }
            if (type.GetConstructor(Type.EmptyTypes) == null)
                throw new NotSupportedException($"深拷贝需要 {type} 提供公开的无参构造函数。");
            return Activator.CreateInstance(type);
        }

        private static void CopyDimension(Array source, Array target, int[] indices, int dimension,
            Dictionary<object, object> copies)
        {
            for (int i = source.GetLowerBound(dimension); i <= source.GetUpperBound(dimension); i++)
            {
                indices[dimension] = i;
                if (dimension + 1 == source.Rank)
                    target.SetValue(Copy(source.GetValue(indices), copies), indices);
                else
                    CopyDimension(source, target, indices, dimension + 1, copies);
            }
        }

        private sealed class IdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>获取数组元素类型或唯一的泛型实参。</summary>
        /// <param name="collectionType">要查询的集合或数组类型。</param>
        /// <returns>元素类型，无法确定时返回 null。</returns>
        public static Type GetElementType(Type collectionType)
        {
            if (collectionType.IsArray) return collectionType.GetElementType();
            var arguments = collectionType.GetGenericArguments();
            return arguments.Length == 1 ? arguments[0] : null;
        }
    }
}
