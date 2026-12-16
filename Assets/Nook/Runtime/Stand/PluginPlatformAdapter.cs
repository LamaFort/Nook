// SPEC: §10.1. Передаёт команды через поставленный отправитель X-DOF.
using _4DOF;

namespace Nook
{
    internal sealed class PluginPlatformAdapter : IMotionPlatform
    {
        private static MotionTelemetrySender activeSender;
        private readonly MotionTelemetrySender sender = new();

        public bool Ready => sender.IsReady;
        internal long PacketsWritten => sender.PacketsWritten;
        internal long OverwrittenPackets => sender.OverwrittenPackets;
        internal System.Exception Error => sender.LastError;

        public void Calibrate()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (activeSender != null && activeSender.HasWorker) return;
            activeSender = sender;
            sender.Data.Reset();
            sender.EnableWatchdog();
            sender.Start();
#endif
        }

        public bool Send(MotionCommand command)
        {
            if (!Ready) return false;
            var angles = command.AnglesAndYawRate;
            var accel = command.Acceleration;
            sender.Data.Set(angles.x, angles.y, angles.z, accel.z, accel.x, accel.y);
            sender.RefreshWatchdog();
            return true;
        }

        internal static void ReadExisting(double[] channels) => MotionTelemetrySender.ReadExisting(channels);

        public void Stop()
        {
            sender.Data.Reset();
            sender.Stop();
            if (!sender.HasWorker && activeSender == sender) activeSender = null;
        }
    }
}
