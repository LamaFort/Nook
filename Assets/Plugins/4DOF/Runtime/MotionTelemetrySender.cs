using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;

namespace _4DOF
{
    /// <summary>
    /// Отправляет телеметрию в приложение X-DOF через общую память Windows.
    ///
    /// Каждые <see cref="SendIntervalMs"/> миллисекунд фоновый поток записывает
    /// шесть чисел double из <see cref="Data"/> в MemoryMappedFile с именем
    /// <see cref="MapName"/>. X-DOF и эмулятор платформы читают этот же блок.
    ///
    /// Формат совпадает с пакетом 2DOF, поэтому в сцене должен работать только
    /// ОДИН отправитель: два отправителя будут перетирать данные друг друга,
    /// и платформа начнёт дёргаться между ними.
    /// </summary>
    public sealed class MotionTelemetrySender : IDisposable
    {
        /// <summary>Имя общей памяти. Должно совпадать с ключом в X-DOF.</summary>
        public const string MapName = "2DOFMemoryDataGrabber";

        /// <summary>Период отправки, мс.</summary>
        public const int SendIntervalMs = 20;
        // Keep the mapping alive long enough for an external reader to sample neutral.
        private const int NeutralPackets = 20;

        /// <summary>Данные, которые уходят на платформу.</summary>
        public MotionTelemetryData Data { get; } = new MotionTelemetryData();

        /// <summary>Идёт ли отправка.</summary>
        public bool IsSending => _running && _thread != null && _thread.IsAlive;

        public bool IsReady => _ready && _running;
        public long PacketsWritten => Interlocked.Read(ref _packetsWritten);
        public long OverwrittenPackets => Interlocked.Read(ref _overwrittenPackets);
        public void EnableWatchdog() => Interlocked.Exchange(ref _heartbeat, System.Diagnostics.Stopwatch.GetTimestamp());
        public void RefreshWatchdog() => EnableWatchdog();

        public bool HasWorker => _thread?.IsAlive == true;
        public Exception LastError => _lastError;

        private Thread _thread;
        private volatile bool _running;
        private volatile bool _ready;
        private volatile Exception _lastError;
        private long _heartbeat, _packetsWritten, _overwrittenPackets;

        /// <summary>Запускает фоновую отправку. Повторный вызов ничего не делает.</summary>
        public void Start()
        {
            if (HasWorker)
            {
                return;
            }

            _lastError = null;
            Interlocked.Exchange(ref _packetsWritten, 0);
            Interlocked.Exchange(ref _overwrittenPackets, 0);
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "4DOF telemetry sender" };
            _thread.Start();
        }

        /// <summary>
        /// Останавливает отправку. Перед остановкой в память записываются нули,
        /// чтобы платформа плавно ушла в нейтраль, а не застыла в наклоне.
        /// </summary>
        public void Stop()
        {
            if (_thread == null)
            {
                return;
            }

            _running = false;
            if (_thread.Join(SendIntervalMs * 2)) _thread = null;
        }

        public void Dispose() => Stop();

        public static void ReadExisting(double[] channels)
        {
            using var file = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            using var accessor = file.CreateViewAccessor(0, MotionTelemetryData.ChannelCount * sizeof(double), MemoryMappedFileAccess.Read);
            accessor.ReadArray(0, channels, 0, MotionTelemetryData.ChannelCount);
        }

        private void Loop()
        {
            try { SendLoop(); }
            catch (Exception exception) { _lastError = exception; }
            finally { _ready = _running = false; }
        }

        private void SendLoop()
        {
            var buffer = new double[MotionTelemetryData.ChannelCount];
            var readback = new double[MotionTelemetryData.ChannelCount];
            var size = sizeof(double) * MotionTelemetryData.ChannelCount;

            using var file = OpenWritableMapping(size);
            using var accessor = file.CreateViewAccessor(0, size);

            _ready = true;
            while (_running)
            {
                if (PacketsWritten != 0)
                {
                    accessor.ReadArray(0, readback, 0, readback.Length);
                    for (int i = 0; i < buffer.Length; i++)
                    {
                        if (readback[i] == buffer[i]) continue;
                        Interlocked.Increment(ref _overwrittenPackets);
                        break;
                    }
                }

                long heartbeat = Interlocked.Read(ref _heartbeat);
                if (heartbeat != 0 && System.Diagnostics.Stopwatch.GetTimestamp() - heartbeat > System.Diagnostics.Stopwatch.Frequency / 2)
                    Array.Clear(buffer, 0, buffer.Length);
                else
                    Data.CopyTo(buffer);
                accessor.WriteArray(0, buffer, 0, buffer.Length);
                Interlocked.Increment(ref _packetsWritten);
                Thread.Sleep(SendIntervalMs);
            }

            _running = false;
            Array.Clear(buffer, 0, buffer.Length);
            int packets = Interlocked.Read(ref _heartbeat) == 0 ? 1 : NeutralPackets;
            for (int i = 0; i < packets; i++)
            {
                accessor.WriteArray(0, buffer, 0, buffer.Length);
                if (i == 0) accessor.Flush();
                if (i + 1 < packets) Thread.Sleep(SendIntervalMs);
            }
        }

        private static MemoryMappedFile OpenWritableMapping(int size)
        {
            try { return MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.ReadWrite); }
            catch (FileNotFoundException) { return MemoryMappedFile.CreateOrOpen(MapName, size); }
        }
    }
}
