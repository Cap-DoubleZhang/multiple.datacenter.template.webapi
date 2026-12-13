namespace multiple.datacenter.template.Audit
{
    /// <summary>
    /// 透传式响应体捕获流。
    /// 将所有写入字节直接转发给底层原始 HTTP 响应流，同时在内存中按上限缓存前 N 字节供审计日志记录，
    /// 既保证接口返回值完整捕获，又避免大文件或流式响应造成内存膨胀。
    /// </summary>
    internal sealed class AuditResponseBodyStream : Stream
    {
        /// <summary>
        /// ASP.NET Core 底层原始 HTTP 响应流，所有写入操作都会透传到该流。
        /// </summary>
        private readonly Stream _innerStream;

        /// <summary>
        /// 内存中允许捕获的最大响应字节数上限（非负整数）。
        /// </summary>
        private readonly int _maxCaptureBytes;

        /// <summary>
        /// 响应体副本的内存缓冲区，仅保存不超过 <see cref="_maxCaptureBytes"/> 字节的前缀数据。
        /// </summary>
        private readonly MemoryStream _captureBuffer;

        /// <summary>
        /// 初始化 <see cref="AuditResponseBodyStream"/> 类的新实例。
        /// </summary>
        /// <param name="innerStream">底层原始 HTTP 响应流。</param>
        /// <param name="maxCaptureBytes">允许缓存的响应体最大字节数；若小于 0 则自动归一化为 0。</param>
        public AuditResponseBodyStream(Stream innerStream, int maxCaptureBytes)
        {
            _innerStream = innerStream;
            // 防御性归零：允许调用方传入 0 或负值以彻底关闭内容缓存（仅统计写入总字节数）。
            _maxCaptureBytes = Math.Max(0, maxCaptureBytes);
            // 初始容量限制在 4KB 以内，避免为小响应（如常规 JSON）一次性预分配过大内存，大响应时按需扩容至上限。
            _captureBuffer = new MemoryStream(Math.Min(_maxCaptureBytes, 4096));
        }

        /// <summary>
        /// 累计写入到底层响应流的字节总数。
        /// </summary>
        public long TotalBytesWritten { get; private set; }

        /// <summary>
        /// 捕获缓冲区是否因超出上限而被截断。
        /// </summary>
        public bool IsTruncated { get; private set; }

        /// <summary>
        /// 返回当前已捕获的响应体字节数组副本。
        /// </summary>
        /// <returns>内存中已缓存的响应体字节数组（最多包含 <see cref="_maxCaptureBytes"/> 字节）。</returns>
        public byte[] GetCapturedBytes() => _captureBuffer.ToArray();

        /// <summary>
        /// 获取一个值，指示当前流是否支持读取（恒为 <c>false</c>，仅用于响应写出捕获）。
        /// </summary>
        public override bool CanRead => false;

        /// <summary>
        /// 获取一个值，指示当前流是否支持查找定位（恒为 <c>false</c>）。
        /// </summary>
        public override bool CanSeek => false;

        /// <summary>
        /// 获取一个值，指示底层响应流是否支持写入。
        /// </summary>
        public override bool CanWrite => _innerStream.CanWrite;

        /// <summary>
        /// 获取底层响应流的长度（字节数）。
        /// </summary>
        public override long Length => _innerStream.Length;

        /// <summary>
        /// 获取或设置底层响应流中的当前位置。
        /// </summary>
        public override long Position
        {
            get => _innerStream.Position;
            set => _innerStream.Position = value;
        }

        /// <summary>
        /// 刷新底层响应流的缓冲区。
        /// </summary>
        public override void Flush() => _innerStream.Flush();

        /// <summary>
        /// 异步刷新底层响应流的缓冲区。
        /// </summary>
        /// <param name="cancellationToken">用于取消刷新操作的取消令牌。</param>
        /// <returns>表示异步刷新操作的任务。</returns>
        public override Task FlushAsync(CancellationToken cancellationToken) =>
            _innerStream.FlushAsync(cancellationToken);

        /// <summary>
        /// 不支持的读取操作；调用时始终抛出 <see cref="NotSupportedException"/>。
        /// </summary>
        /// <param name="buffer">目标字节数组。</param>
        /// <param name="offset">开始写入的偏移量。</param>
        /// <param name="count">最多读取的字节数。</param>
        /// <returns>永远不会正常返回，始终抛出异常。</returns>
        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException("AuditResponseBodyStream does not support reading.");

        /// <summary>
        /// 不支持的流定位操作；调用时始终抛出 <see cref="NotSupportedException"/>。
        /// </summary>
        /// <param name="offset">相对于参考位置的字节偏移量。</param>
        /// <param name="origin">参考位置枚举值。</param>
        /// <returns>永远不会正常返回，始终抛出异常。</returns>
        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException("AuditResponseBodyStream does not support seeking.");

        /// <summary>
        /// 设置底层响应流的长度。
        /// </summary>
        /// <param name="value">目标流长度（字节）。</param>
        public override void SetLength(long value) => _innerStream.SetLength(value);

        /// <summary>
        /// 将字节数组片段先按上限捕获到内存缓冲区，再同步双写透传至底层响应流。
        /// </summary>
        /// <param name="buffer">包含待写入数据的字节数组。</param>
        /// <param name="offset">数组中开始写入的起始索引。</param>
        /// <param name="count">要写入的字节数。</param>
        public override void Write(byte[] buffer, int offset, int count)
        {
            // 先捕获副本再转发，保证即使底层流后续异步复用或修改外部状态，内存副本也与写出内容一致。
            Capture(buffer.AsSpan(offset, count));
            _innerStream.Write(buffer, offset, count);
        }

        /// <summary>
        /// 将只读字节跨度先按上限捕获到内存缓冲区，再同步双写透传至底层响应流。
        /// </summary>
        /// <param name="buffer">包含待写入数据的只读字节跨度。</param>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Capture(buffer);
            _innerStream.Write(buffer);
        }

        /// <summary>
        /// 将单个字节先按上限捕获到内存缓冲区，再同步双写透传至底层响应流。
        /// </summary>
        /// <param name="value">要写入的单个字节。</param>
        public override void WriteByte(byte value)
        {
            // 在栈上构造单字节 Span 以复用统一的 Capture 计数与截断逻辑。
            Span<byte> single = [value];
            Capture(single);
            _innerStream.WriteByte(value);
        }

        /// <summary>
        /// 将字节数组片段先按上限捕获到内存缓冲区，再异步双写透传至底层响应流。
        /// </summary>
        /// <param name="buffer">包含待写入数据的字节数组。</param>
        /// <param name="offset">数组中开始写入的起始索引。</param>
        /// <param name="count">要写入的字节数。</param>
        /// <param name="cancellationToken">用于取消异步写入的取消令牌。</param>
        /// <returns>表示底层响应流异步写入操作的任务。</returns>
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            // 在启动底层异步 I/O 前同步完成内存捕获，避免调用方复用缓冲区导致数据竞争。
            Capture(buffer.AsSpan(offset, count));
            return _innerStream.WriteAsync(buffer, offset, count, cancellationToken);
        }

        /// <summary>
        /// 将只读字节内存块先按上限捕获到内存缓冲区，再异步双写透传至底层响应流。
        /// </summary>
        /// <param name="buffer">包含待写入数据的只读字节内存块。</param>
        /// <param name="cancellationToken">用于取消异步写入的取消令牌。</param>
        /// <returns>表示底层响应流异步写入操作的值任务。</returns>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Capture(buffer.Span);
            return _innerStream.WriteAsync(buffer, cancellationToken);
        }

        /// <summary>
        /// 统计写入总字节数，并在不超过 <see cref="_maxCaptureBytes"/> 上限的前提下将字节数据拷贝到内存缓冲区。
        /// </summary>
        /// <param name="data">本次写入的数据切片。</param>
        private void Capture(ReadOnlySpan<byte> data)
        {
            // 边界条件 1：空写入直接忽略，不改变总字节数与截断标志。
            if (data.IsEmpty)
            {
                return;
            }

            // 无论是否已达到捕获上限，均持续累加真实写出的总字节数（用于二进制或大响应体大小记录）。
            TotalBytesWritten += data.Length;

            // 边界条件 2：捕获上限为 0 时不缓存任何字节，有实际数据写入即标记为已截断。
            if (_maxCaptureBytes <= 0)
            {
                IsTruncated = true;
                return;
            }

            // 边界条件 3：缓冲区已满时不再拷贝，仅标记截断并直接返回，防止内存无限增长。
            var remaining = _maxCaptureBytes - (int)_captureBuffer.Length;
            if (remaining <= 0)
            {
                IsTruncated = true;
                return;
            }

            // 按剩余可用额度截取本次数据的前缀写入内存缓冲；若本次仅拷贝了部分字节则置位截断标志。
            var toCopy = Math.Min(remaining, data.Length);
            _captureBuffer.Write(data[..toCopy]);
            if (toCopy < data.Length)
            {
                IsTruncated = true;
            }
        }

        /// <summary>
        /// 释放当前包装流持有的内存捕获缓冲区，但不释放底层原始 HTTP 响应流。
        /// </summary>
        /// <param name="disposing">若为 <c>true</c>，则释放托管资源（<see cref="_captureBuffer"/>）。</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _captureBuffer.Dispose();
            }

            // 注意：绝不释放底层 _innerStream（其生命周期由 ASP.NET Core 服务器宿主托管）。
            base.Dispose(disposing);
        }
    }
}
