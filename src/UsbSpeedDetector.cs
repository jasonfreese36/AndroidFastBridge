using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AndroidFastBridge
{
    public static class UsbSpeedDetector
    {
        private static readonly Guid GUID_DEVINTERFACE_USB_HUB = new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");
        private const uint DIGCF_PRESENT = 0x02;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_WRITE = 0x02;
        private const uint OPEN_EXISTING = 3;

        private const uint IOCTL_USB_GET_NODE_INFORMATION = 0x00220408;
        private const uint IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION = 0x00220410;
        private const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX = 0x00220448;
        private const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 = 0x0022045C;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_HUB_DESCRIPTOR
        {
            public byte bDescriptorLength;
            public byte bDescriptorType;
            public byte bNumberOfPorts;
            public ushort wHubCharacteristics;
            public byte bPowerOnToPowerGood;
            public byte bHubControlCurrent;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
            public byte[] bRemoveAndPowerMask;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_NODE_INFORMATION
        {
            public uint NodeType;
            public USB_HUB_DESCRIPTOR HubDescriptor;
            public byte HubIsBusPowered;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_DEVICE_DESCRIPTOR
        {
            public byte bLength;
            public byte bDescriptorType;
            public ushort bcdUSB;
            public byte bDeviceClass;
            public byte bDeviceSubClass;
            public byte bDeviceProtocol;
            public byte bMaxPacketSize0;
            public ushort idVendor;
            public ushort idProduct;
            public ushort bcdDevice;
            public byte iManufacturer;
            public byte iProduct;
            public byte iSerialNumber;
            public byte bNumConfigurations;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_NODE_CONNECTION_INFORMATION_EX
        {
            public uint ConnectionIndex;
            public USB_DEVICE_DESCRIPTOR DeviceDescriptor;
            public byte CurrentConfigurationValue;
            public byte Speed;
            public byte DeviceIsHub;
            public ushort DeviceAddress;
            public uint NumberOfOpenPipes;
            public uint ConnectionStatus;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_NODE_CONNECTION_INFORMATION_EX_V2
        {
            public uint ConnectionIndex;
            public uint Length;
            public uint SupportedUsbProtocols;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USB_DESCRIPTOR_REQUEST
        {
            public uint ConnectionIndex;
            public byte bmRequest;
            public byte bRequest;
            public ushort wValue;
            public ushort wIndex;
            public ushort wLength;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(
            ref Guid ClassGuid,
            IntPtr Enumerator,
            IntPtr hwndParent,
            uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr DeviceInfoSet,
            IntPtr DeviceInfoData,
            ref Guid InterfaceClassGuid,
            uint MemberIndex,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr DeviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
            IntPtr DeviceInterfaceDetailData,
            uint DeviceInterfaceDetailDataSize,
            out uint RequiredSize,
            IntPtr DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            uint nInBufferSize,
            IntPtr lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static List<UsbSpeedInfo> EnumerateConnectedUsbDevices()
        {
            List<UsbSpeedInfo> results = new List<UsbSpeedInfo>();
            Guid hubGuid = GUID_DEVINTERFACE_USB_HUB;
            IntPtr hDevInfo = SetupDiGetClassDevs(ref hubGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (hDevInfo == new IntPtr(-1)) return results;

            try
            {
                uint idx = 0;
                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                while (SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref hubGuid, idx++, ref ifData))
                {
                    uint reqSize = 0;
                    SetupDiGetDeviceInterfaceDetail(hDevInfo, ref ifData, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                    if (reqSize == 0) continue;

                    IntPtr pDetail = Marshal.AllocHGlobal((int)reqSize);
                    try
                    {
                        Marshal.WriteInt32(pDetail, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref ifData, pDetail, reqSize, out reqSize, IntPtr.Zero))
                        {
                            string hubPath = Marshal.PtrToStringUni(new IntPtr(pDetail.ToInt64() + 4));
                            ProbeHub(hubPath, results);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pDetail);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hDevInfo);
            }

            return results;
        }

        private static void ProbeHub(string hubPath, List<UsbSpeedInfo> results)
        {
            IntPtr hHub = CreateFile(hubPath, GENERIC_WRITE, FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (hHub == new IntPtr(-1)) return;

            try
            {
                int nodeSize = Marshal.SizeOf(typeof(USB_NODE_INFORMATION));
                IntPtr pNode = Marshal.AllocHGlobal(nodeSize);
                try
                {
                    uint returned = 0;
                    if (!DeviceIoControl(hHub, IOCTL_USB_GET_NODE_INFORMATION, pNode, (uint)nodeSize, pNode, (uint)nodeSize, out returned, IntPtr.Zero))
                    {
                        return;
                    }

                    USB_NODE_INFORMATION nodeInfo = (USB_NODE_INFORMATION)Marshal.PtrToStructure(pNode, typeof(USB_NODE_INFORMATION));
                    int portCount = nodeInfo.HubDescriptor.bNumberOfPorts;
                    for (uint port = 1; port <= portCount; port++)
                    {
                        ProbePort(hHub, port, results);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pNode);
                }
            }
            finally
            {
                CloseHandle(hHub);
            }
        }

        private static void ProbePort(IntPtr hHub, uint port, List<UsbSpeedInfo> results)
        {
            const int connBufSize = 4096;
            IntPtr pConn = Marshal.AllocHGlobal(connBufSize);
            try
            {
                Marshal.WriteInt32(pConn, (int)port);
                uint returned = 0;
                if (!DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX, pConn, (uint)connBufSize, pConn, (uint)connBufSize, out returned, IntPtr.Zero))
                {
                    return;
                }

                USB_NODE_CONNECTION_INFORMATION_EX ci = (USB_NODE_CONNECTION_INFORMATION_EX)Marshal.PtrToStructure(
                    pConn, typeof(USB_NODE_CONNECTION_INFORMATION_EX));

                // ConnectionStatus == 1 means DeviceConnected
                if (ci.ConnectionStatus != 1 || ci.DeviceIsHub != 0)
                {
                    return;
                }

                uint v2Proto = 0;
                uint v2Flags = 0;
                int v2Size = Marshal.SizeOf(typeof(USB_NODE_CONNECTION_INFORMATION_EX_V2));
                IntPtr pV2 = Marshal.AllocHGlobal(v2Size);
                try
                {
                    USB_NODE_CONNECTION_INFORMATION_EX_V2 v2 = new USB_NODE_CONNECTION_INFORMATION_EX_V2();
                    v2.ConnectionIndex = port;
                    v2.Length = (uint)v2Size;
                    v2.SupportedUsbProtocols = 0x07;
                    Marshal.StructureToPtr(v2, pV2, false);
                    if (DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, pV2, (uint)v2Size, pV2, (uint)v2Size, out returned, IntPtr.Zero))
                    {
                        v2 = (USB_NODE_CONNECTION_INFORMATION_EX_V2)Marshal.PtrToStructure(
                            pV2, typeof(USB_NODE_CONNECTION_INFORMATION_EX_V2));
                        v2Proto = v2.SupportedUsbProtocols;
                        v2Flags = v2.Flags;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pV2);
                }

                string serial = string.Empty;
                if (ci.DeviceDescriptor.iSerialNumber > 0)
                {
                    serial = QueryUsbStringDescriptor(hHub, port, ci.DeviceDescriptor.iSerialNumber);
                }

                UsbSpeedInfo info = BuildSpeedInfo(ci, v2Proto, v2Flags, serial);
                results.Add(info);
            }
            finally
            {
                Marshal.FreeHGlobal(pConn);
            }
        }

        private static string QueryUsbStringDescriptor(IntPtr hHub, uint port, byte stringIndex)
        {
            int hdrSize = Marshal.SizeOf(typeof(USB_DESCRIPTOR_REQUEST));
            const int maxData = 256;
            int totalSize = hdrSize + maxData;
            IntPtr buf = Marshal.AllocHGlobal(totalSize);
            try
            {
                byte[] zero = new byte[totalSize];
                Marshal.Copy(zero, 0, buf, totalSize);

                USB_DESCRIPTOR_REQUEST req = new USB_DESCRIPTOR_REQUEST();
                req.ConnectionIndex = port;
                req.bmRequest = 0x80;
                req.bRequest = 0x06;
                req.wValue = (ushort)((0x03 << 8) | stringIndex);
                req.wIndex = 0x0409;
                req.wLength = maxData;
                Marshal.StructureToPtr(req, buf, false);

                uint returned = 0;
                if (DeviceIoControl(hHub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, buf, (uint)totalSize, buf, (uint)totalSize, out returned, IntPtr.Zero))
                {
                    if (returned > hdrSize + 2)
                    {
                        byte bLength = Marshal.ReadByte(buf, hdrSize);
                        byte bType = Marshal.ReadByte(buf, hdrSize + 1);
                        if (bType == 0x03 && bLength > 2 && hdrSize + bLength <= returned)
                        {
                            int strBytes = bLength - 2;
                            byte[] raw = new byte[strBytes];
                            Marshal.Copy(new IntPtr(buf.ToInt64() + hdrSize + 2), raw, 0, strBytes);
                            return Encoding.Unicode.GetString(raw).TrimEnd('\0');
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
            return string.Empty;
        }

        private static UsbSpeedInfo BuildSpeedInfo(
            USB_NODE_CONNECTION_INFORMATION_EX ci,
            uint v2Proto,
            uint v2Flags,
            string serial)
        {
            UsbSpeedInfo info = new UsbSpeedInfo();
            info.Found = true;
            info.VendorId = ci.DeviceDescriptor.idVendor;
            info.ProductId = ci.DeviceDescriptor.idProduct;
            info.SerialNumber = serial ?? string.Empty;
            info.UsbSpeedCode = ci.Speed;
            info.BcdUsb = ci.DeviceDescriptor.bcdUSB;
            info.V2SupportedProtocols = v2Proto;
            info.V2Flags = v2Flags;

            bool isOperatingSuperSpeedPlus = (v2Flags & 0x04) != 0;
            bool isOperatingSuperSpeed = (v2Flags & 0x01) != 0 || ci.Speed >= 3;
            bool isCapableSuperSpeed = (v2Flags & 0x02) != 0;
            bool isCapableSuperSpeedPlus = (v2Flags & 0x08) != 0;
            bool capableButDowngraded = !isOperatingSuperSpeed && !isOperatingSuperSpeedPlus && isCapableSuperSpeed;
            info.IsBottleneckWarning = capableButDowngraded;

            if (isOperatingSuperSpeedPlus)
            {
                info.UsbSpeedCode = 4;
                info.IsHighSpeedOrBetter = true;
                info.LinkSpeedMbps = 10000;
                info.ProtocolName = "USB 3.1/3.2 Gen2 SuperSpeed+";
                info.DisplayText = "USB 3.2 Gen2 (10 Gbps+)";
            }
            else if (isOperatingSuperSpeed)
            {
                info.UsbSpeedCode = 3;
                info.IsHighSpeedOrBetter = true;
                info.LinkSpeedMbps = 5000;
                info.ProtocolName = "USB 3.0 / 3.2 Gen1 SuperSpeed";
                info.DisplayText = "USB 3.0 / 3.2 Gen1 (5 Gbps)";
            }
            else if (ci.Speed == 0)
            {
                info.LinkSpeedMbps = 2;
                info.ProtocolName = "USB 1.0 Low-Speed";
                info.DisplayText = "USB 1.0 (1.5 Mbps)";
                info.IsHighSpeedOrBetter = false;
            }
            else if (ci.Speed == 1)
            {
                info.LinkSpeedMbps = 12;
                info.ProtocolName = "USB 1.1 Full-Speed";
                info.DisplayText = "USB 1.1 (12 Mbps)";
                info.IsHighSpeedOrBetter = false;
            }
            else if (ci.Speed == 2)
            {
                info.LinkSpeedMbps = 480;
                info.ProtocolName = "USB 2.0 High-Speed";
                info.DisplayText = capableButDowngraded
                    ? "USB 2.0 (480 Mbps ⚠ 可升级USB3)"
                    : "USB 2.0 (480 Mbps)";
                info.IsHighSpeedOrBetter = true;
            }

            StringBuilder tip = new StringBuilder();
            tip.AppendFormat("协议标准: {0}\n", info.ProtocolName);
            tip.AppendFormat("理论带宽: {0}\n", info.LinkSpeedMbps >= 1000 ? (info.LinkSpeedMbps / 1000) + " Gbps" : info.LinkSpeedMbps + " Mbps");
            tip.AppendFormat("设备标识: VID={0:X4} PID={1:X4} (bcdUSB 0x{2:X4}, V2Flags=0x{3:X})",
                info.VendorId, info.ProductId, info.BcdUsb, v2Flags);
            if (!string.IsNullOrEmpty(info.SerialNumber))
            {
                tip.AppendFormat("\nUSB 序列号: {0}", info.SerialNumber);
            }
            if (isOperatingSuperSpeed && !isOperatingSuperSpeedPlus && isCapableSuperSpeedPlus)
            {
                tip.Append("\n提示: 设备硬件支持 USB 3.2 Gen2 (10 Gbps)，当前以 5 Gbps SuperSpeed 稳定运行。");
            }
            if (capableButDowngraded)
            {
                tip.Append("\n⚠ 性能提示: 手机支持 USB 3.x 高速模式，但当前以 USB 2.0 (480 Mbps) 连接。\n建议更换支持 USB 3.0/3.1 的原装数据线或插到电脑蓝色/红色 USB 3.x 接口以获得数倍传输速度。");
            }
            info.TooltipDetail = tip.ToString();
            return info;
        }

        public static UsbSpeedInfo MatchDeviceSpeed(string pnpDeviceId, string serialNumber)
        {
            List<UsbSpeedInfo> all = EnumerateConnectedUsbDevices();
            ushort vid = 0;
            ushort pid = 0;
            bool hasVidPid = TryExtractVidPid(pnpDeviceId, out vid, out pid);

            if (!string.IsNullOrEmpty(serialNumber))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (!string.IsNullOrEmpty(all[i].SerialNumber) &&
                        string.Equals(all[i].SerialNumber, serialNumber, StringComparison.OrdinalIgnoreCase))
                    {
                        return all[i];
                    }
                }
            }

            if (!string.IsNullOrEmpty(pnpDeviceId))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (!string.IsNullOrEmpty(all[i].SerialNumber) &&
                        pnpDeviceId.IndexOf(all[i].SerialNumber, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return all[i];
                    }
                }
            }

            if (hasVidPid)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].VendorId == vid && all[i].ProductId == pid)
                    {
                        return all[i];
                    }
                }
            }

            UsbSpeedInfo fallback = new UsbSpeedInfo();
            if (hasVidPid)
            {
                fallback.VendorId = vid;
                fallback.ProductId = pid;
                fallback.DisplayText = string.Format("USB 连接 (VID:{0:X4} PID:{1:X4})", vid, pid);
            }
            else if (!string.IsNullOrEmpty(serialNumber) && serialNumber.Contains(":"))
            {
                fallback.DisplayText = "无线 ADB (Wi-Fi)";
                fallback.ProtocolName = "Wi-Fi ADB";
                fallback.TooltipDetail = "当前通过局域网 Wi-Fi ADB 连接。";
            }
            return fallback;
        }

        public static bool TryExtractVidPid(string pnpId, out ushort vid, out ushort pid)
        {
            vid = 0;
            pid = 0;
            if (string.IsNullOrEmpty(pnpId)) return false;

            Match m = Regex.Match(pnpId, @"vid_([0-9a-fA-F]{4})&pid_([0-9a-fA-F]{4})", RegexOptions.IgnoreCase);
            if (!m.Success) return false;

            try
            {
                vid = Convert.ToUInt16(m.Groups[1].Value, 16);
                pid = Convert.ToUInt16(m.Groups[2].Value, 16);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
