using Microsoft.Extensions.Logging;
using System;

namespace MasterServer.Lib.Logging
{
    /// <summary>为 ILogger 提供常用级别的日志扩展，支持结构化消息模板。</summary>
    public static class LogExtensions
    {
        #region Debug

        /// <summary>记录调试级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Debug(this ILogger logger, string message)
        {
            logger.LogDebug(message);
        }

        /// <summary>记录调试级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Debug(this ILogger logger, string message, params object[] args)
        {
            logger.LogDebug(message, args);
        }

        #endregion Debug

        #region Info

        /// <summary>记录信息级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Info(this ILogger logger, string message)
        {
            logger.LogInformation(message);
        }

        /// <summary>记录信息级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Info(this ILogger logger, string message, params object[] args)
        {
            logger.LogInformation(message, args);
        }

        #endregion Info

        #region Warn

        /// <summary>记录警告级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Warn(this ILogger logger, string message)
        {
            logger.LogWarning(message);
        }

        /// <summary>记录警告级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Warn(this ILogger logger, string message, params object[] args)
        {
            logger.LogWarning(message, args);
        }

        /// <summary>记录警告级别日志及异常详情。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Warn(this ILogger logger, Exception exception, string message)
        {
            logger.LogWarning(exception, message);
        }

        /// <summary>记录警告级别日志及异常详情，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Warn(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogWarning(exception, message, args);
        }

        #endregion Warn

        #region Error

        /// <summary>记录错误级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Error(this ILogger logger, string message)
        {
            logger.LogError(message);
        }

        /// <summary>记录错误级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Error(this ILogger logger, string message, params object[] args)
        {
            logger.LogError(message, args);
        }

        /// <summary>记录错误级别日志及异常详情。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        public static void Error(this ILogger logger, Exception exception)
        {
            logger.LogError(exception, exception.Message);
        }

        /// <summary>记录错误级别日志及异常详情。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Error(this ILogger logger, Exception exception, string message)
        {
            logger.LogError(exception, message);
        }

        /// <summary>记录错误级别日志及异常详情，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Error(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogError(exception, message, args);
        }

        #endregion Error

        #region Fatal

        /// <summary>记录严重错误级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Fatal(this ILogger logger, string message)
        {
            logger.LogCritical(message);
        }

        /// <summary>记录严重错误级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Fatal(this ILogger logger, string message, params object[] args)
        {
            logger.LogCritical(message, args);
        }

        /// <summary>记录严重错误级别日志及异常详情。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        public static void Fatal(this ILogger logger, Exception exception)
        {
            logger.LogCritical(exception, exception.Message);
        }

        /// <summary>记录严重错误级别日志及异常详情。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Fatal(this ILogger logger, Exception exception, string message)
        {
            logger.LogCritical(exception, message);
        }

        /// <summary>记录严重错误级别日志及异常详情，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="exception">需要记录的异常。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Fatal(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogCritical(exception, message, args);
        }

        #endregion Fatal

        #region Trace

        /// <summary>记录跟踪级别日志。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">要写入日志的消息。</param>
        public static void Trace(this ILogger logger, string message)
        {
            logger.LogTrace(message);
        }

        /// <summary>记录跟踪级别日志，按位置填充消息模板。</summary>
        /// <param name="logger">用于写入日志的记录器。</param>
        /// <param name="message">消息模板，参数按占位符出现的顺序绑定。</param>
        /// <param name="args">按模板占位符顺序提供的参数。</param>
        public static void Trace(this ILogger logger, string message, params object[] args)
        {
            logger.LogTrace(message, args);
        }

        #endregion Trace
    }
}