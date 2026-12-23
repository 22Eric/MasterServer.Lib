using Microsoft.Extensions.Logging;
using System;

namespace MasterServer.Lib.Logging
{
    /// <summary>
    /// ILogger 扩展方法，提供便捷的日志记录方式
    /// </summary>
    public static class LogExtensions
    {
        #region Debug

        /// <summary>
        /// 记录 Debug 级别日志
        /// </summary>
        public static void Debug(this ILogger logger, string message)
        {
            logger.LogDebug(message);
        }

        /// <summary>
        /// 记录 Debug 级别日志（带格式化参数）
        /// </summary>
        public static void Debug(this ILogger logger, string message, params object[] args)
        {
            logger.LogDebug(message, args);
        }

        #endregion Debug

        #region Info

        /// <summary>
        /// 记录 Info 级别日志
        /// </summary>
        public static void Info(this ILogger logger, string message)
        {
            logger.LogInformation(message);
        }

        /// <summary>
        /// 记录 Info 级别日志（带格式化参数）
        /// </summary>
        public static void Info(this ILogger logger, string message, params object[] args)
        {
            logger.LogInformation(message, args);
        }

        #endregion Info

        #region Warn

        /// <summary>
        /// 记录 Warning 级别日志
        /// </summary>
        public static void Warn(this ILogger logger, string message)
        {
            logger.LogWarning(message);
        }

        /// <summary>
        /// 记录 Warning 级别日志（带格式化参数）
        /// </summary>
        public static void Warn(this ILogger logger, string message, params object[] args)
        {
            logger.LogWarning(message, args);
        }

        /// <summary>
        /// 记录 Warning 级别日志（带异常）
        /// </summary>
        public static void Warn(this ILogger logger, Exception exception, string message)
        {
            logger.LogWarning(exception, message);
        }

        /// <summary>
        /// 记录 Warning 级别日志（带异常和格式化参数）
        /// </summary>
        public static void Warn(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogWarning(exception, message, args);
        }

        #endregion Warn

        #region Error

        /// <summary>
        /// 记录 Error 级别日志
        /// </summary>
        public static void Error(this ILogger logger, string message)
        {
            logger.LogError(message);
        }

        /// <summary>
        /// 记录 Error 级别日志（带格式化参数）
        /// </summary>
        public static void Error(this ILogger logger, string message, params object[] args)
        {
            logger.LogError(message, args);
        }

        /// <summary>
        /// 记录 Error 级别日志（仅异常）
        /// </summary>
        public static void Error(this ILogger logger, Exception exception)
        {
            logger.LogError(exception, exception.Message);
        }

        /// <summary>
        /// 记录 Error 级别日志（带异常）
        /// </summary>
        public static void Error(this ILogger logger, Exception exception, string message)
        {
            logger.LogError(exception, message);
        }

        /// <summary>
        /// 记录 Error 级别日志（带异常和格式化参数）
        /// </summary>
        public static void Error(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogError(exception, message, args);
        }

        #endregion Error

        #region Fatal

        /// <summary>
        /// 记录 Fatal/Critical 级别日志
        /// </summary>
        public static void Fatal(this ILogger logger, string message)
        {
            logger.LogCritical(message);
        }

        /// <summary>
        /// 记录 Fatal/Critical 级别日志（带格式化参数）
        /// </summary>
        public static void Fatal(this ILogger logger, string message, params object[] args)
        {
            logger.LogCritical(message, args);
        }

        /// <summary>
        /// 记录 Fatal/Critical 级别日志（仅异常）
        /// </summary>
        public static void Fatal(this ILogger logger, Exception exception)
        {
            logger.LogCritical(exception, exception.Message);
        }

        /// <summary>
        /// 记录 Fatal/Critical 级别日志（带异常）
        /// </summary>
        public static void Fatal(this ILogger logger, Exception exception, string message)
        {
            logger.LogCritical(exception, message);
        }

        /// <summary>
        /// 记录 Fatal/Critical 级别日志（带异常和格式化参数）
        /// </summary>
        public static void Fatal(this ILogger logger, Exception exception, string message, params object[] args)
        {
            logger.LogCritical(exception, message, args);
        }

        #endregion Fatal

        #region Trace

        /// <summary>
        /// 记录 Trace 级别日志
        /// </summary>
        public static void Trace(this ILogger logger, string message)
        {
            logger.LogTrace(message);
        }

        /// <summary>
        /// 记录 Trace 级别日志（带格式化参数）
        /// </summary>
        public static void Trace(this ILogger logger, string message, params object[] args)
        {
            logger.LogTrace(message, args);
        }

        #endregion Trace
    }
}