// Thin wrapper around the Windows Core Audio (WASAPI) interfaces the app needs.
// Method order in each interface must match the Windows headers exactly.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SoundbarAlive
{
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Format; public int Id;
        public PropertyKey(string format, int id) { Format = new Guid(format); Id = id; }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public short Type;
        [FieldOffset(8)] public IntPtr Pointer;
        [FieldOffset(8)] public uint UInt;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormatEx
    {
        public ushort FormatTag; public ushort Channels; public uint SamplesPerSec;
        public uint AvgBytesPerSec; public ushort BlockAlign; public ushort BitsPerSample; public ushort ExtraSize;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator { }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, ref WaveFormatEx format, ref Guid session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, ref WaveFormatEx format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    /// <summary>One sound output as shown to the user.</summary>
    sealed class OutputInfo
    {
        public string Id;
        public string Name;
        public bool IsDefault;
        public bool IsDigital;
        public override string ToString() { return Name; }
    }

    static class CoreAudio
    {
        public const int Active = 1;
        const int Render = 0, Multimedia = 1, ClsCtxAll = 23;
        static PropertyKey friendlyName = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);

        static PropertyKey formFactor = new PropertyKey("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);

        public static IMMDeviceEnumerator CreateEnumerator() { return (IMMDeviceEnumerator)new MMDeviceEnumerator(); }

        public static void Release(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }

        public static T Activate<T>(IMMDevice device) where T : class
        {
            Guid iid = typeof(T).GUID; object o;
            int hr = device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o);
            if (hr < 0) throw new COMException("Could not open the sound output", hr);
            return (T)o;
        }

        static string ReadName(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(0, out store) < 0) return "Unknown output";
            try
            {
                PropVariant v; PropertyKey key = friendlyName;
                if (store.GetValue(ref key, out v) < 0) return "Unknown output";
                string name = v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null;
                PropVariantClear(ref v);
                return string.IsNullOrEmpty(name) ? "Unknown output" : name;
            }
            finally { Release(store); }
        }

        /// <summary>HDMI, DisplayPort and optical outputs report form factor 7, 8 or 9.</summary>
        static bool ReadIsDigital(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(0, out store) < 0) return false;
            try
            {
                PropVariant v; PropertyKey key = formFactor;
                return store.GetValue(ref key, out v) >= 0 && v.Type == 19 && v.UInt >= 7 && v.UInt <= 9;
            }
            finally { Release(store); }
        }

        /// <summary>All outputs that are connected right now.</summary>
        public static List<OutputInfo> ListOutputs()
        {
            var list = new List<OutputInfo>();
            IMMDeviceEnumerator en = CreateEnumerator();
            IMMDeviceCollection all = null;
            try
            {
                string defaultId = null; IMMDevice d;
                if (en.GetDefaultAudioEndpoint(Render, Multimedia, out d) >= 0) { d.GetId(out defaultId); Release(d); }
                if (en.EnumAudioEndpoints(Render, Active, out all) < 0) return list;
                int n; all.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    if (all.Item(i, out d) < 0) continue;
                    try
                    {
                        string id; if (d.GetId(out id) < 0) continue;
                        list.Add(new OutputInfo { Id = id, Name = ReadName(d), IsDefault = id == defaultId, IsDigital = ReadIsDigital(d) });
                    }
                    finally { Release(d); }
                }
            }
            finally { Release(all); Release(en); }
            return list;
        }

        /// <summary>Whether Windows has this output muted, and its volume in dB (0 is full).</summary>
        public static void ReadVolume(string id, out bool muted, out float db)
        {
            muted = false; db = 0;
            IMMDevice d = OpenDevice(id); IAudioEndpointVolume v = null;
            try
            {
                v = Activate<IAudioEndpointVolume>(d); int m;
                if (v.GetMute(out m) >= 0) muted = m != 0;
                v.GetMasterVolumeLevel(out db);
            }
            finally { Release(v); Release(d); }
        }

        public static IMMDevice OpenDevice(string id)
        {
            IMMDeviceEnumerator en = CreateEnumerator();
            try
            {
                IMMDevice d; int hr = en.GetDevice(id, out d);
                if (hr < 0) throw new COMException("That sound output is gone", hr);
                return d;
            }
            finally { Release(en); }
        }
    }
}
