using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>【高级】手动注册 XML 驱动类型。一般应用建议使用 PlcConfig.LoadFile。</summary>
    public class Installer
    {
        /// <summary>【高级】进程共享的 XML 扩展类型列表。请在启动时配置，避免并发修改。</summary>
        public static List<Type> ExtraXmlTypes = new List<Type>();

        internal static readonly object RegistrationLock = new object();

        /// <summary>【高级】按模块名注册驱动的 XML 类型。直接加载配置推荐 PlcConfig.LoadFile。</summary>
        /// <param name="module">驱动模块名，例如 S7Net 或 ModbusRtu。</param>
        public static void Install(string module)
        {
            lock (RegistrationLock) InstallCore(module);
        }

        private static void InstallCore(string module)
        {
            Assembly assembly = typeof(Installer).Assembly;
            string assemblyName = $"{assembly.GetName().Name}.{module}";

            Assembly childAssembly = Assembly.Load(assemblyName);

            // 安全加载类型，忽略加载失败的类型
            List<Type> childInstallers = new List<Type>();
            try
            {
                var allTypes = childAssembly.GetTypes();
                childInstallers = allTypes
                    .Where(t => t.BaseType?.FullName == "MasterServer.Lib.Plc.Installer")
                    .ToList();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // 获取成功加载的类型
                var loadedTypes = ex.Types.Where(t => t != null).ToList();
                childInstallers = loadedTypes
                    .Where(t => t.BaseType?.FullName == "MasterServer.Lib.Plc.Installer")
                    .ToList();

                // 可选：记录加载失败的类型
                if (ex.LoaderExceptions.Length > 0)
                {
                    System.Diagnostics.Debug.WriteLine("类型加载异常：");
                    foreach (var loaderEx in ex.LoaderExceptions)
                    {
                        System.Diagnostics.Debug.WriteLine(loaderEx?.Message);
                    }
                }
            }

            if (childInstallers.Count > 1)
            {
                throw new Exception("不允许注册多种类型的PLC");
            }
            if (childInstallers.Count == 0)
            {
                throw new Exception("未找到需注册的PLC");
            }

            // 触发子Installer的静态构造函数，确保类型注册
            Type childInstaller = childInstallers[0];
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(childInstaller.TypeHandle);
        }
    }
}