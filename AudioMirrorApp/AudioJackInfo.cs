using System.Runtime.InteropServices;

namespace AudioMirrorApp;

internal static class AudioJackInfo
{
    // Windows SDK devicetopology.h. The driver value is shown verbatim.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SinkInfo
    {
        public int ConnectionType;
        public ushort ManufacturerId;
        public ushort ProductId;
        public ushort AudioLatency;
        public int HdcpCapable;
        public int AiCapable;
        public byte DescriptionLength;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Description;
        public uint PortLow;
        public int PortHigh;
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        void GetConnectorCount(out uint count);
        void GetConnector(uint index, out IConnector connector);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        void GetType(out int type);
        void GetDataFlow(out int flow);
        void ConnectTo(IConnector connector);
        void Disconnect();
        void IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
        void GetConnectedTo(out IConnector connector);
    }

    [ComImport, Guid("AE2DE0E4-5BCA-4F2D-AA46-5D13F8FDB3A9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPart
    {
        void GetName(out IntPtr name);
        void GetLocalId(out uint id);
        void GetGlobalId(out IntPtr id);
        void GetPartType(out int type);
        void GetSubType(out Guid type);
        void GetControlInterfaceCount(out uint count);
        void GetControlInterface(uint index, out IntPtr control);
        void EnumPartsIncoming(out IntPtr parts);
        void EnumPartsOutgoing(out IntPtr parts);
        void GetTopologyObject(out IDeviceTopology topology);
        void Activate(uint clsContext, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("D9BD72ED-290F-4581-9FF3-61027A8FE532")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsJackSinkInformation
    {
        [PreserveSig] int GetJackSinkInformation(out SinkInfo info);
    }

    public static ushort? ReadLatency(CoreAudio.IMMDevice device)
    {
        object? topology = null;
        try
        {
            var iid = typeof(IDeviceTopology).GUID;
            device.Activate(ref iid, CoreAudio.ClsCtxAll, IntPtr.Zero, out topology);
            var deviceTopology = (IDeviceTopology)topology;
            deviceTopology.GetConnectorCount(out var count);
            for (var index = 0u; index < count; index++)
            {
                IConnector? endpoint = null;
                IConnector? adapter = null;
                object? service = null;
                try
                {
                    deviceTopology.GetConnector(index, out endpoint);
                    endpoint.IsConnected(out var connected);
                    if (connected)
                    {
                        endpoint.GetConnectedTo(out adapter);
                        if (adapter is IPart part)
                        {
                            iid = typeof(IKsJackSinkInformation).GUID;
                            part.Activate(CoreAudio.ClsCtxAll, ref iid, out service);
                            if (((IKsJackSinkInformation)service).GetJackSinkInformation(out var info) == 0 &&
                                info.ConnectionType is 0 or 1)
                            {
                                return info.AudioLatency;
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidCastException)
                {
                    // The connector may not expose sink information.
                }
                finally
                {
                    CoreAudio.ReleaseComObject(service);
                    CoreAudio.ReleaseComObject(adapter);
                    CoreAudio.ReleaseComObject(endpoint);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            // Sink information is optional and must not prevent playback.
        }
        finally
        {
            CoreAudio.ReleaseComObject(topology);
        }
        return null;
    }
}
