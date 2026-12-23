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
    public class ServiceInstaller
    {
        // Retain the public fields for callers that customize the builder before registration.
        public static ContainerBuilder ContainerBuilder = new ContainerBuilder();
        public static IContainer ServiceContainer = null;
        private static readonly object Gate = new object();
        private static ILoggerFactory _installedFactory;
        private static bool _changing;

        public static void RegisterToIocFromAssembly(params string[] assembleNames) =>
            RegisterToIocFromAssembly(null, assembleNames);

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

        /// <summary>只构建一个根容器。重新初始化前需调用 Shutdown。</summary>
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

        /// <summary>创建独立作用域。使用方负责释放作用域。</summary>
        public static ILifetimeScope BeginLifetimeScope()
        {
            var root = Volatile.Read(ref ServiceContainer) ?? throw new InvalidOperationException("容器尚未初始化。");
            return root.BeginLifetimeScope();
        }

        public static T Resolve<T>()
        {
            var root = Volatile.Read(ref ServiceContainer);
            return root == null ? default(T) : root.Resolve<T>();
        }

        public static IEnumerable<T> ResolveList<T>()
        {
            var root = Volatile.Read(ref ServiceContainer);
            return root == null ? Array.Empty<T>() : ResolveList<T>(root);
        }

        public static IEnumerable<T> ResolveList<T>(ILifetimeScope scope)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            return scope.Resolve<IEnumerable<Meta<T>>>()
                .OrderBy(m => m.Metadata.TryGetValue("Order", out var value) && value is int order ? order : 0)
                .Select(m => m.Value).ToList();
        }

        /// <summary>释放根容器及其拥有的服务。调用前应先结束所有业务作用域。</summary>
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
