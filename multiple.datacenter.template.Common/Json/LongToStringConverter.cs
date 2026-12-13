using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace multiple.datacenter.template.Common.Json
{
    /// <summary>
    /// 全局 <see cref="long"/> JSON 转换器。
    /// 序列化时将 64 位整数（如雪花 ID）输出为字符串，避免前端 JavaScript 超过 Number.MAX_SAFE_INTEGER（2^53 - 1）导致精度丢失；
    /// 反序列化时同时兼容 JSON 字符串与 JSON 数字。
    /// </summary>
    public sealed class LongToStringConverter : JsonConverter<long>
    {
        /// <summary>
        /// 将 JSON 字符串或 JSON 数字反序列化为 64 位整数（<see cref="long"/>）。
        /// </summary>
        /// <param name="reader">UTF-8 JSON 读取器</param>
        /// <param name="typeToConvert">目标转换类型</param>
        /// <param name="options">JSON 序列化配置选项</param>
        /// <returns>解析得到的 64 位整数值</returns>
        /// <exception cref="JsonException">当 JSON 标记类型不受支持、字符串格式非法或数值超出 64 位整数范围时抛出</exception>
        public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // 优先兼容前端以字符串形式回传的雪花 ID（使用 InvariantCulture 避免区域格式差异）
            if (reader.TokenType == JsonTokenType.String)
            {
                var text = reader.GetString();
                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                throw new JsonException($"无法将字符串 \"{text}\" 转换为 64 位整数（long）。");
            }

            // 同时兼容传统调用方或内部测试直接传入的 JSON 数字字面量
            if (reader.TokenType == JsonTokenType.Number)
            {
                if (reader.TryGetInt64(out var number))
                {
                    return number;
                }

                throw new JsonException("数值超出 64 位整数（long）范围或格式无效。");
            }

            // 其余标记类型（如 null、对象、数组、布尔值）均视为非法输入
            throw new JsonException($"无法将 JSON 标记类型 {reader.TokenType} 转换为 64 位整数（long）。");
        }

        /// <summary>
        /// 将 64 位整数序列化为 JSON 字符串，防止 JavaScript 浮点精度丢失。
        /// </summary>
        /// <param name="writer">UTF-8 JSON 写入器</param>
        /// <param name="value">待序列化的 64 位整数</param>
        /// <param name="options">JSON 序列化配置选项</param>
        public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
        {
            // 使用区域无关格式输出为 JSON 字符串，确保大整数在前端完全保真
            writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// 将 JSON 对象属性名反序列化为 64 位整数（用于 <c>Dictionary&lt;long, T&gt;</c> 等以 <see cref="long"/> 为键的场景）。
        /// </summary>
        /// <param name="reader">UTF-8 JSON 读取器</param>
        /// <param name="typeToConvert">目标转换类型</param>
        /// <param name="options">JSON 序列化配置选项</param>
        /// <returns>解析得到的 64 位整数键</returns>
        /// <exception cref="JsonException">当属性名无法解析为有效 64 位整数时抛出</exception>
        public override long ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // JSON 对象键恒为字符串，按严格整数规则解析为 long
            var text = reader.GetString();
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            throw new JsonException($"无法将属性名 \"{text}\" 转换为 64 位整数（long）。");
        }

        /// <summary>
        /// 将 64 位整数键序列化为 JSON 对象属性名（用于 <c>Dictionary&lt;long, T&gt;</c> 等场景）。
        /// </summary>
        /// <param name="writer">UTF-8 JSON 写入器</param>
        /// <param name="value">待序列化的 64 位整数键</param>
        /// <param name="options">JSON 序列化配置选项</param>
        public override void WriteAsPropertyName(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
        {
            writer.WritePropertyName(value.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// 全局可空 <see cref="long"/>（long?）JSON 转换器。
    /// 序列化时将非空值输出为字符串、空值输出为 null；
    /// 反序列化时兼容 null、空/空白字符串（转为 null）、数字字符串以及 JSON 数字。
    /// </summary>
    public sealed class NullableLongToStringConverter : JsonConverter<long?>
    {
        /// <summary>
        /// 将 JSON <c>null</c>、空白字符串、数字字符串或 JSON 数字反序列化为可空 64 位整数（<c>long?</c>）。
        /// </summary>
        /// <param name="reader">UTF-8 JSON 读取器</param>
        /// <param name="typeToConvert">目标转换类型</param>
        /// <param name="options">JSON 序列化配置选项</param>
        /// <returns>解析得到的可空 64 位整数；遇到 JSON <c>null</c> 或空白字符串时返回 <c>null</c></returns>
        /// <exception cref="JsonException">当非空输入格式非法或超出 64 位整数范围时抛出</exception>
        public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // 显式 JSON null 直接映射为 C# null
            if (reader.TokenType == JsonTokenType.Null)
            {
                return null;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                // 前端表单清空可选 ID 字段时常提交 "" 或空白字符串，统一视为空值处理
                var text = reader.GetString();
                if (string.IsNullOrWhiteSpace(text))
                {
                    return null;
                }

                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                throw new JsonException($"无法将字符串 \"{text}\" 转换为可空 64 位整数（long?）。");
            }

            // 兼容直接传入 JSON 数字字面量的调用方
            if (reader.TokenType == JsonTokenType.Number)
            {
                if (reader.TryGetInt64(out var number))
                {
                    return number;
                }

                throw new JsonException("数值超出 64 位整数（long?）范围或格式无效。");
            }

            throw new JsonException($"无法将 JSON 标记类型 {reader.TokenType} 转换为可空 64 位整数（long?）。");
        }

        /// <summary>
        /// 将可空 64 位整数序列化为 JSON 字符串（有值时）或 JSON <c>null</c>（空值时）。
        /// </summary>
        /// <param name="writer">UTF-8 JSON 写入器</param>
        /// <param name="value">待序列化的可空 64 位整数</param>
        /// <param name="options">JSON 序列化配置选项</param>
        public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
        {
            // 非空值按字符串输出以防 JS 精度丢失，空值输出标准 JSON null
            if (value.HasValue)
            {
                writer.WriteStringValue(value.Value.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }
}
