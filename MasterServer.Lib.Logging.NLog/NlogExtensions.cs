using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NLog;
using NLog.Extensions.Logging;
using System;

namespace MasterServer.Lib.Logging
{
    /// <summary>在依赖注入或独立应用中配置 NLog 日志。</summary>
    public static class NlogExtensions
    {
        private static readonly object Gate = new object();
        private static ILoggerFactory _ownedFactory;

        /// <summary>刷新日志，释放独立初始化的日志工厂并关闭全局 NLog。请先停止写日志的任务。</summary>
        public static void ShutdownNLog()
        {
            lock (Gate)
            {
                var owned = _ownedFactory;
                _ownedFactory = null;
                LogProvider.TryResetLoggerFactory(owned);
                try { LogManager.Flush(); }
                finally
                {
                    try { owned?.Dispose(); }
                    finally { LogManager.Shutdown(); }
                }
            }
        }

        /// <summary>【推荐】为服务集合配置 NLog，清除此前注册的日志提供程序。</summary>
        /// <param name="services">要配置日志的服务集合。</param>
        /// <param name="configFile">NLog 配置文件路径，留空使用内置配置。</param>
        /// <param name="monthsToKeep">内置配置的日志保留月数，默认三个月。</param>
        /// <returns>原服务集合，可继续注册其他服务。</returns>
        public static IServiceCollection AddNlog(this IServiceCollection services, string configFile = null, int monthsToKeep = 3)
        {
            try
            {
                services.AddLogging(builder =>
                {
                    builder.ClearProviders();
                    builder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);

                    if (!string.IsNullOrEmpty(configFile))
                    {
                        LogManager.Setup().LoadConfigurationFromFile(configFile);
                    }
                    else
                    {
                        // 使用默认配置（控制台 + 文件）
                        var config = CreateDefaultNLogConfiguration(monthsToKeep: monthsToKeep);
                        LogManager.Configuration = config;
                    }

                    builder.AddNLog(new NLogProviderOptions { ShutdownOnDispose = false });
                });
            }
            catch (Exception ex)
            {
                // 记录到控制台作为后备
                Console.WriteLine($"NLog 初始化失败: {ex.Message}");
                throw;
            }

            return services;
        }

        /// <summary>在独立应用中初始化 NLog 并安装日志工厂。应用退出时调用 ShutdownNLog。</summary>
        /// <param name="configFile">NLog 配置文件路径，留空使用内置配置。</param>
        /// <param name="logDirectory">内置配置的日志目录，默认为 logs。</param>
        /// <param name="minLevel">内置配置的最低日志级别，默认 Debug。</param>
        /// <param name="monthsToKeep">内置配置的日志保留月数，默认三个月。</param>
        public static void InitializeNLog(string configFile = null, string logDirectory = "logs", NLog.LogLevel minLevel = null, int monthsToKeep = 3)
        {
            lock (Gate)
            {
                if (!string.IsNullOrEmpty(configFile))
                    LogManager.Setup().LoadConfigurationFromFile(configFile);
                else
                    LogManager.Configuration = CreateDefaultNLogConfiguration(logDirectory, minLevel, monthsToKeep);

                var previous = _ownedFactory;
                _ownedFactory = LoggerFactory.Create(builder =>
                {
                    builder.ClearProviders();
                    builder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
                    builder.AddNLog(new NLogProviderOptions { ShutdownOnDispose = false });
                });
                LogProvider.SetLoggerFactory(_ownedFactory);
                previous?.Dispose();
            }
        }

        // 创建默认的 NLog 配置（控制台 + 文件，异步写入）
        private static NLog.Config.LoggingConfiguration CreateDefaultNLogConfiguration(string logDirectory = "logs", NLog.LogLevel minLevel = null, int monthsToKeep = 3)
        {
            minLevel = minLevel ?? NLog.LogLevel.Debug;

            var config = new NLog.Config.LoggingConfiguration();

            // 控制台目标
            var consoleTarget = new NLog.Targets.ConsoleTarget("console")
            {
                Layout = "${longdate}|${level:uppercase=true}|${logger}|${message}${onexception:${newline}${exception:format=tostring}}"
            };
            var asyncConsoleTarget = new NLog.Targets.Wrappers.AsyncTargetWrapper(consoleTarget)
            {
                Name = "asyncConsole",
                QueueLimit = 5000,
                OverflowAction = NLog.Targets.Wrappers.AsyncTargetWrapperOverflowAction.Block
            };
            config.AddTarget(asyncConsoleTarget);
            config.AddRule(minLevel, NLog.LogLevel.Fatal, asyncConsoleTarget);

            // 文件目标（异步，单文件夹归档）
            var fileTarget = new NLog.Targets.FileTarget("file")
            {
                FileName = $"{logDirectory}/${{shortdate}}.log",
                Layout = "${longdate}|${level:uppercase=true}|${logger}|${message}${onexception:${newline}${exception:format=tostring}}",
                MaxArchiveDays = monthsToKeep * 31,
                KeepFileOpen = true
            };
            var asyncFileTarget = new NLog.Targets.Wrappers.AsyncTargetWrapper(fileTarget)
            {
                Name = "asyncFile",
                QueueLimit = 5000,
                OverflowAction = NLog.Targets.Wrappers.AsyncTargetWrapperOverflowAction.Block
            };
            config.AddTarget(asyncFileTarget);
            config.AddRule(minLevel, NLog.LogLevel.Fatal, asyncFileTarget);

            // 错误日志单独文件（异步，单文件夹归档）
            var errorFileTarget = new NLog.Targets.FileTarget("errorFile")
            {
                FileName = $"{logDirectory}/${{shortdate}}-error.log",
                Layout = "${longdate}|${level:uppercase=true}|${logger}|${message}${onexception:${newline}${exception:format=tostring}}",
                MaxArchiveDays = monthsToKeep * 31, // 按月保留，估算每月最多31个文件
                KeepFileOpen = true
            };
            var asyncErrorFileTarget = new NLog.Targets.Wrappers.AsyncTargetWrapper(errorFileTarget)
            {
                Name = "asyncErrorFile",
                QueueLimit = 5000,
                OverflowAction = NLog.Targets.Wrappers.AsyncTargetWrapperOverflowAction.Block
            };
            config.AddTarget(asyncErrorFileTarget);
            config.AddRule(NLog.LogLevel.Error, NLog.LogLevel.Fatal, asyncErrorFileTarget);

            return config;
        }
    }
}