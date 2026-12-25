using Autofac;
using Autofac.Extensions.DependencyInjection;
using Autofac.Features.Metadata;
using MasterServer.Lib.Ioc.Attributes;
using MasterServer.Lib.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace MasterServer.Lib.Ioc
{
    /// <summary>管理应用的 Autofac 根容器。启动时注册一次，退出前结束业务作用域并调用 Shutdown。</summary>
    public class ServiceInstaller
    {
        // Retain the public fields for callers that customize the builder before registration.
        /// <summary>【高级】构建前用于手动注册的构建器。重启容器时需重新注册。</summary>
        public static ContainerBuilder ContainerBuilder = new ContainerBuilder();
        /// <summary>【兼容】当前根容器，未初始化时为 null。业务操作优先使用 BeginLifetimeScope。</summary>
        public static IContainer ServiceContainer = null;
        private static readonly object Gate = new object();
        private static ILoggerFactory _installedFactory;
        private static bool _changing;

        /// <summary>按名称或文件路径加载程序集并扫描标记的服务。已有程序集对象时优先使用 RegisterAssemblies。</summary>
        /// <param name="assembleNames">程序集名称或路径，相对路径基于应用程序目录。</param>
        public static void RegisterToIocFromAssembly(params string[] assembleNames) =>
            RegisterToIocFromAssembly(null, assembleNames);

        /// <summary>导入服务集合并按名称或路径扫描程序集。重新初始化前先调用 Shutdown。</summary>
        /// <param name="services">要导入的服务集合，无需导入时可传 null。</param>
        /// <param name="assembleNames">程序集名称或路径，相对路径基于应用程序目录。</param>
        public static void RegisterToIocFromAssembly(IServiceCollection services, params string[] assembleNames)
        {
            if (assembleNames == null) throw new ArgumentNullException(nameof(assembleNames));
            RegisterAssemblies(services, assembleNames.Select(LoadAssembly).ToArray());
        }

        private static Assembly LoadAssembly(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("程序集名称不能为空。", nameof(name));
            if (Path.IsPathRooted(name) || name.Contains("/") || name.Contains("\\") ||
                name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, name));
                return Assembly.LoadFrom(path);
            }
            return Assembly.Load(name);
        }

        /// <summary>【推荐】导入服务集合并扫描指定程序集，构建唯一的根容器。重新注册前先调用 Shutdown。</summary>
        /// <param name="services">要导入的服务集合，无需导入时可传 null。</param>
        /// <param name="assemblies">要扫描的程序集，不能包含空项。</param>
        public static void RegisterAssemblies(IServiceCollection services, params Assembly[] assemblies)
        {
            if (assemblies == null) throw new ArgumentNullException(nameof(assemblies));
            if (assemblies.Any(assembly => assembly == null))
                throw new ArgumentException("程序集不能为空。", nameof(assemblies));

            ContainerBuilder builder;
            lock (Gate)
            {
                if (_changing || ServiceContainer != null)
                    throw new InvalidOperationException("容器已经初始化或正在切换，请先完成 Shutdown。");
                _changing = true;
                builder = ContainerBuilder;
                ContainerBuilder = new ContainerBuilder();
            }

            IContainer root = null;
            try
            {
                if (services != null) builder.Populate(services);
                foreach (var type in assemblies.Distinct().SelectMany(a => a.GetTypes()))
                {
                    if (!type.IsClass || type.IsAbstract || type.ContainsGenericParameters) continue;
                    bool service = type.IsDefined(typeof(RepositoryAttribute), false) ||
                        type.IsDefined(typeof(ServiceAttribute), false);
                    if (!service && !type.IsDefined(typeof(PageAttribute), false)) continue;

                    var registration = builder.RegisterType(type).AsSelf().PropertiesAutowired()
                        .RegisterProtoType(type.GetCustomAttribute<ScopedAttribute>())
                        .RegisterOrder(type.GetCustomAttribute<OrderAttribute>());
                    if (service) registration.AsImplementedInterfaces();
                }

                root = builder.Build();
                var factory = root.ResolveOptional<ILoggerFactory>();
                if (factory != null) LogProvider.SetLoggerFactory(factory);
                _installedFactory = factory;
                Volatile.Write(ref ServiceContainer, root);
            }
            catch
            {
                root?.Dispose();
                throw;
            }
            finally { lock (Gate) _changing = false; }
        }

        /// <summary>【推荐】创建独立业务作用域。异步操作完成后由调用方释放。</summary>
        /// <returns>供本次业务使用的子作用域。</returns>
        public static ILifetimeScope BeginLifetimeScope()
        {
            var root = Volatile.Read(ref ServiceContainer) ?? throw new InvalidOperationException("容器尚未初始化。");
            return root.BeginLifetimeScope();
        }

        /// <summary>从根容器解析服务。作用域服务宜在 BeginLifetimeScope 返回的作用域内解析。</summary>
        /// <typeparam name="T">已注册的服务类型。</typeparam>
        /// <returns>已注册的服务。容器未初始化时返回类型默认值。</returns>
        public static T Resolve<T>()
        {
            var root = Volatile.Read(ref ServiceContainer);
            return root == null ? default(T) : root.Resolve<T>();
        }

        /// <summary>按 Order 升序从根容器解析服务。</summary>
        /// <typeparam name="T">已注册的服务类型。</typeparam>
        /// <returns>服务列表，容器未初始化时为空。</returns>
        public static IEnumerable<T> ResolveList<T>()
        {
            var root = Volatile.Read(ref ServiceContainer);
            return root == null ? Array.Empty<T>() : ResolveList<T>(root);
        }

        /// <summary>按 Order 升序从指定作用域解析服务。</summary>
        /// <typeparam name="T">已注册的服务类型。</typeparam>
        /// <param name="scope">解析服务的业务作用域。</param>
        /// <returns>属于该作用域的服务列表。</returns>
        public static IEnumerable<T> ResolveList<T>(ILifetimeScope scope)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            return scope.Resolve<IEnumerable<Meta<T>>>()
                .OrderBy(m => m.Metadata.TryGetValue("Order", out var value) && value is int order ? order : 0)
                .Select(m => m.Value).ToList();
        }

        /// <summary>释放根容器及其拥有的服务。调用前先结束业务作用域，重启时重新注册服务。</summary>
        public static void Shutdown()
        {
            IContainer root;
            lock (Gate)
            {
                if (_changing) throw new InvalidOperationException("容器正在切换。");
                root = ServiceContainer;
                if (root == null) return;
                _changing = true;
                Volatile.Write(ref ServiceContainer, null);
            }
            try { root.Dispose(); }
            finally
            {
                LogProvider.TryResetLoggerFactory(_installedFactory);
                _installedFactory = null;
                lock (Gate) _changing = false;
            }
        }
    }
}
