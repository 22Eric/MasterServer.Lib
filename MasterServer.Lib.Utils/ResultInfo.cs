using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MasterServer.Lib.Utils
{
    /// <summary>
    /// 不带内容的结果实体
    /// </summary>
    public class ResultInfo
    {
        /// <summary>
        /// 是否成功  true成功|false失败
        /// </summary>
        public bool IsSuccess { get; set; }
        /// <summary>
        /// 结果消息
        /// </summary>
        public string Message { get; set; }


        /// <summary>
        /// 返回成功
        /// </summary>
        /// <returns></returns>
        public static ResultInfo Success(string message = null)
        {
            return new ResultInfo
            {
                IsSuccess = true,
                Message = message
            };
        }


        /// <summary>
        /// 返回失败
        /// </summary>
        /// <param name="data">消息</param>
        /// <returns></returns>
        public static ResultInfo Error(string message)
        {
            return new ResultInfo
            {
                IsSuccess = false,
                Message = message
            };
        }
    }

    /// <summary>
    /// 结果信息实体对象
    /// </summary>
    /// <typeparam name="T">结果数据类型</typeparam>
    public class ResultInfo<T> : ResultInfo
    {
        /// <summary>
        /// 结果数据
        /// </summary>
        public T Data { get; set; }


        /// <summary>
        /// 返回成功
        /// </summary>
        /// <returns></returns>
        public static ResultInfo<T> Success()
        {
            return new ResultInfo<T>
            {
                IsSuccess = true
            };
        }

        /// <summary>
        /// 返回成功
        /// </summary>
        /// <param name="data">结果数据</param>
        /// <returns></returns>
        public static ResultInfo<T> Success(T data)
        {
            return new ResultInfo<T>
            {
                IsSuccess = true,
                Data = data
            };
        }

        /// <summary>
        /// 返回成功
        /// </summary>
        /// <param name="data">结果数据</param>
        /// <param name="message">结果消息</param>
        /// <returns></returns>
        public static ResultInfo<T> Success(T data, string message)
        {
            return new ResultInfo<T>
            {
                IsSuccess = true,
                Data = data,
                Message = message
            };
        }

        /// <summary>
        /// 返回失败
        /// </summary>
        /// <returns></returns>
        public static ResultInfo<T> Error()
        {
            return new ResultInfo<T>
            {
                IsSuccess = false
            };
        }

        /// <summary>
        /// 返回失败
        /// </summary>
        /// <param name="data">结果数据</param>
        /// <returns></returns>
        public static ResultInfo<T> Error(T data)
        {
            return new ResultInfo<T>
            {
                IsSuccess = false,
                Data = data
            };
        }

        /// <summary>
        /// 返回失败
        /// </summary>
        /// <param name="data">结果数据</param>
        /// <returns></returns>
        public new static ResultInfo<T> Error(string message)
        {
            return new ResultInfo<T>
            {
                IsSuccess = false,
                Message = message
            };
        }

        /// <summary>
        /// 返回失败
        /// </summary>
        /// <param name="data">结果数据</param>
        /// <param name="message">结果消息</param>
        /// <returns></returns>
        public static ResultInfo<T> Error(T data, string message)
        {
            return new ResultInfo<T>
            {
                IsSuccess = false,
                Data = data,
                Message = message
            };
        }
    }
}
