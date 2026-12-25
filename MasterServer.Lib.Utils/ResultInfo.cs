using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MasterServer.Lib.Utils
{
    /// <summary>表示操作是否成功以及供调用方查看的消息。</summary>
    public class ResultInfo
    {
        /// <summary>操作是否成功。应先判断此标志再处理结果。</summary>
        public bool IsSuccess { get; set; }
        /// <summary>操作消息，未提供时可为 null。</summary>
        public string Message { get; set; }


        /// <summary>创建成功结果，可附带说明。</summary>
        /// <param name="message">操作结果的说明文本。</param>
        /// <returns>成功的操作结果。</returns>
        public static ResultInfo Success(string message = null)
        {
            return new ResultInfo
            {
                IsSuccess = true,
                Message = message
            };
        }


        /// <summary>创建带失败原因的结果。</summary>
        /// <param name="message">操作结果的说明文本。</param>
        /// <returns>失败的操作结果。</returns>
        public static ResultInfo Error(string message)
        {
            return new ResultInfo
            {
                IsSuccess = false,
                Message = message
            };
        }
    }

    /// <summary>携带业务数据的操作结果，失败时也可以附带数据。</summary>
    /// <typeparam name="T">操作附带的数据类型。</typeparam>
    public class ResultInfo<T> : ResultInfo
    {
        /// <summary>操作附带的数据。请通过 IsSuccess 判断操作结果。</summary>
        public T Data { get; set; }


        /// <summary>创建不指定数据的成功结果。</summary>
        /// <returns>数据为类型默认值的成功结果。</returns>
        public static ResultInfo<T> Success()
        {
            return new ResultInfo<T>
            {
                IsSuccess = true
            };
        }

        /// <summary>创建携带业务数据的成功结果。</summary>
        /// <param name="data">本次操作附带的数据。</param>
        /// <returns>包含指定数据的成功结果。</returns>
        public static ResultInfo<T> Success(T data)
        {
            return new ResultInfo<T>
            {
                IsSuccess = true,
                Data = data
            };
        }

        /// <summary>创建携带数据和说明的成功结果。</summary>
        /// <param name="data">本次操作附带的数据。</param>
        /// <param name="message">操作结果的说明文本。</param>
        /// <returns>包含指定数据和消息的成功结果。</returns>
        public static ResultInfo<T> Success(T data, string message)
        {
            return new ResultInfo<T>
            {
                IsSuccess = true,
                Data = data,
                Message = message
            };
        }

        /// <summary>创建不指定原因或数据的失败结果。</summary>
        /// <returns>数据为类型默认值的失败结果。</returns>
        public static ResultInfo<T> Error()
        {
            return new ResultInfo<T>
            {
                IsSuccess = false
            };
        }

        /// <summary>创建携带业务数据的失败结果。</summary>
        /// <param name="data">本次操作附带的数据。</param>
        /// <returns>包含指定数据的失败结果。</returns>
        public static ResultInfo<T> Error(T data)
        {
            return new ResultInfo<T>
            {
                IsSuccess = false,
                Data = data
            };
        }

        /// <summary>创建带错误消息的失败结果。</summary>
        /// <param name="message">操作结果的说明文本。</param>
        /// <returns>包含指定消息的失败结果。</returns>
        public new static ResultInfo<T> Error(string message)
        {
            return new ResultInfo<T>
            {
                IsSuccess = false,
                Message = message
            };
        }

        /// <summary>创建携带数据和错误消息的失败结果。</summary>
        /// <param name="data">本次操作附带的数据。</param>
        /// <param name="message">操作结果的说明文本。</param>
        /// <returns>包含指定数据和消息的失败结果。</returns>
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
