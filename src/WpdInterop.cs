using System;
using System.Runtime.InteropServices;
using ComTypes = System.Runtime.InteropServices.ComTypes;

namespace AndroidFastBridge
{
    internal static class WpdGuids
    {
        public static readonly Guid CLSID_PortableDeviceManager = new Guid("0af10cec-2ecd-4b92-9581-34f6ae0637f3");
        public static readonly Guid CLSID_PortableDeviceFTM = new Guid("f7c0039a-4762-488a-b4b3-760ef9a1ba9b");
        public static readonly Guid CLSID_PortableDeviceValues = new Guid("0c15d503-d017-47ce-9016-7b3f978721cc");
        public static readonly Guid CLSID_PortableDeviceKeyCollection = new Guid("de2d022d-2480-43be-97f0-d1fa2cf98f4f");
        public static readonly Guid CLSID_PortableDevicePropVariantCollection = new Guid("08a99e2f-6d6d-4b80-af5a-baf2bcbe4cb9");

        public static readonly Guid WPD_CONTENT_TYPE_FOLDER = new Guid("27e2e392-a111-48e0-ab0c-e17705a05f85");
        public static readonly Guid WPD_CONTENT_TYPE_FUNCTIONAL_OBJECT = new Guid("99ed0160-17ff-4c44-9d98-1d7a6f941921");
        public static readonly Guid WPD_CONTENT_TYPE_GENERIC_FILE = new Guid("0085e0a6-8d34-45d7-bc5c-447e59c73d48");

        public static readonly Guid WPD_OBJECT_FORMAT_UNSPECIFIED = new Guid("30000000-ae6c-4804-98ba-c57b46965fe7");
        public static readonly Guid WPD_OBJECT_FORMAT_PROPERTIES_ONLY = new Guid("30010000-ae6c-4804-98ba-c57b46965fe7");

        public static readonly Guid WPD_FUNCTIONAL_CATEGORY_STORAGE = new Guid("23f05bbc-15de-4c2a-a55b-c5af5ce41294");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;

        public PROPERTYKEY(Guid fmtid, uint pid)
        {
            this.fmtid = fmtid;
            this.pid = pid;
        }
    }

    internal static class WpdKeys
    {
        private static readonly Guid WPD_OBJECT_PROPERTIES_V1 = new Guid("ef6b490d-5cd8-437a-affc-da8b60ee4a3c");
        private static readonly Guid WPD_STORAGE_PROPERTIES_V1 = new Guid("01a3057a-74d6-4e80-bea7-dc4c212ce50a");
        private static readonly Guid WPD_CLIENT_INFORMATION_V1 = new Guid("204d9f0c-2292-4080-9f42-40664e70f859");
        private static readonly Guid WPD_RESOURCE_V1 = new Guid("e81e79be-34f0-41bf-b53f-f1a06ae87842");
        private static readonly Guid WPD_FUNCTIONAL_PROPERTIES_V1 = new Guid("8f052d93-abca-4fc5-a5ac-b01df4dbe598");

        public static readonly PROPERTYKEY WPD_OBJECT_ID = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 2);
        public static readonly PROPERTYKEY WPD_OBJECT_PARENT_ID = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 3);
        public static readonly PROPERTYKEY WPD_OBJECT_NAME = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 4);
        public static readonly PROPERTYKEY WPD_OBJECT_FORMAT = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 6);
        public static readonly PROPERTYKEY WPD_OBJECT_CONTENT_TYPE = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 7);
        public static readonly PROPERTYKEY WPD_OBJECT_SIZE = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 11);
        public static readonly PROPERTYKEY WPD_OBJECT_ORIGINAL_FILE_NAME = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 12);
        public static readonly PROPERTYKEY WPD_OBJECT_DATE_MODIFIED = new PROPERTYKEY(WPD_OBJECT_PROPERTIES_V1, 19);

        public static readonly PROPERTYKEY WPD_FUNCTIONAL_OBJECT_CATEGORY = new PROPERTYKEY(WPD_FUNCTIONAL_PROPERTIES_V1, 2);
        public static readonly PROPERTYKEY WPD_STORAGE_CAPACITY = new PROPERTYKEY(WPD_STORAGE_PROPERTIES_V1, 4);
        public static readonly PROPERTYKEY WPD_STORAGE_FREE_SPACE_IN_BYTES = new PROPERTYKEY(WPD_STORAGE_PROPERTIES_V1, 5);

        public static readonly PROPERTYKEY WPD_CLIENT_NAME = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 2);
        public static readonly PROPERTYKEY WPD_CLIENT_MAJOR_VERSION = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 3);
        public static readonly PROPERTYKEY WPD_CLIENT_MINOR_VERSION = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 4);
        public static readonly PROPERTYKEY WPD_CLIENT_REVISION = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 5);
        public static readonly PROPERTYKEY WPD_CLIENT_SECURITY_QUALITY_OF_SERVICE = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 8);
        public static readonly PROPERTYKEY WPD_CLIENT_DESIRED_ACCESS = new PROPERTYKEY(WPD_CLIENT_INFORMATION_V1, 9);

        public static readonly PROPERTYKEY WPD_RESOURCE_DEFAULT = new PROPERTYKEY(WPD_RESOURCE_V1, 0);
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PROPVARIANT
    {
        [FieldOffset(0)]
        public ushort vt;
        [FieldOffset(2)]
        public ushort wReserved1;
        [FieldOffset(4)]
        public ushort wReserved2;
        [FieldOffset(6)]
        public ushort wReserved3;
        [FieldOffset(8)]
        public IntPtr ptrValue;
        [FieldOffset(8)]
        public uint uintVal;
        [FieldOffset(8)]
        public ulong ulongVal;
        [FieldOffset(8)]
        public double doubleVal;
        [FieldOffset(8)]
        public long longVal;
    }

    internal static class PropVariantHelper
    {
        public const ushort VT_EMPTY = 0;
        public const ushort VT_I4 = 3;
        public const ushort VT_DATE = 7;
        public const ushort VT_BSTR = 8;
        public const ushort VT_UI4 = 19;
        public const ushort VT_UI8 = 21;
        public const ushort VT_LPWSTR = 31;
        public const ushort VT_FILETIME = 64;
        public const ushort VT_CLSID = 72;

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PROPVARIANT pvar);

        public static PROPVARIANT FromString(string s)
        {
            PROPVARIANT pv = new PROPVARIANT();
            pv.vt = VT_LPWSTR;
            pv.ptrValue = Marshal.StringToCoTaskMemUni(s ?? string.Empty);
            return pv;
        }
    }

    [ComImport]
    [Guid("a1567595-4c2f-4574-a6fa-ecef917b9a40")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceManager
    {
        void GetDevices(
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] pPnPDeviceIDs,
            [In, Out] ref uint pcPnPDeviceIDs);

        void RefreshDeviceList();

        void GetDeviceFriendlyName(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPnPDeviceID,
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] char[] pDeviceFriendlyName,
            [In, Out] ref uint pcchDeviceFriendlyName);

        void GetDeviceDescription(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPnPDeviceID,
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] char[] pDeviceDescription,
            [In, Out] ref uint pcchDeviceDescription);

        void GetDeviceManufacturer(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPnPDeviceID,
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] char[] pDeviceManufacturer,
            [In, Out] ref uint pcchDeviceManufacturer);

        void GetDeviceProperty(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPnPDeviceID,
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszDevicePropertyName,
            IntPtr pData,
            [In, Out] ref uint pcbData,
            [In, Out] ref uint pdwType);

        void GetPrivateDevices(
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] pPnPDeviceIDs,
            [In, Out] ref uint pcPnPDeviceIDs);
    }

    [ComImport]
    [Guid("625e2df8-6392-4cf0-9ad1-3cfa5f17775c")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDevice
    {
        void Open(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPnPDeviceID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pClientInfo);

        void SendCommand(
            [In] uint dwFlags,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pParameters,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppResults);

        void Content([Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceContent ppContent);
        void Capabilities([Out, MarshalAs(UnmanagedType.Interface)] out IntPtr ppCapabilities);
        void Cancel();
        void Close();
        void Advise(uint dwFlags, IntPtr pCallback, IPortableDeviceValues pParameters, out IntPtr ppszCookie);
        void Unadvise([In, MarshalAs(UnmanagedType.LPWStr)] string pszCookie);
        void GetPnPDeviceID([Out, MarshalAs(UnmanagedType.LPWStr)] out string ppszPnPDeviceID);
    }

    [ComImport]
    [Guid("6a96ed84-7c73-4480-9938-bf5af477d426")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceContent
    {
        void EnumObjects(
            [In] uint dwFlags,
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszParentObjectID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pFilter,
            [Out, MarshalAs(UnmanagedType.Interface)] out IEnumPortableDeviceObjectIDs ppenum);

        void Properties([Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceProperties ppProperties);
        void Transfer([Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceResources ppResources);

        void CreateObjectWithPropertiesOnly(
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pValues,
            [Out, MarshalAs(UnmanagedType.LPWStr)] out string ppszObjectID);

        void CreateObjectWithPropertiesAndData(
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pValues,
            [Out, MarshalAs(UnmanagedType.Interface)] out ComTypes.IStream ppData,
            [In, Out] ref uint pdwOptimalWriteBufferSize,
            [In, Out, MarshalAs(UnmanagedType.LPWStr)] ref string ppszCookie);

        void Delete(
            [In] uint dwOptions,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDevicePropVariantCollection pObjectIDs,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDevicePropVariantCollection ppResults);

        void GetObjectIDsFromPersistentUniqueIDs(
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDevicePropVariantCollection pPersistentUniqueIDs,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDevicePropVariantCollection ppObjectIDs);

        void Cancel();
        void Move(IPortableDevicePropVariantCollection pObjectIDs, string pszDestinationFolderObjectID, out IPortableDevicePropVariantCollection ppResults);
        void Copy(IPortableDevicePropVariantCollection pObjectIDs, string pszDestinationFolderObjectID, out IPortableDevicePropVariantCollection ppResults);
    }

    [ComImport]
    [Guid("10ece955-cf41-4728-bfa0-41eedf1bbf19")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEnumPortableDeviceObjectIDs
    {
        [PreserveSig]
        int Next(
            [In] uint cObjects,
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pObjIDs,
            [Out] out uint pcFetched);

        void Skip([In] uint cObjects);
        void Reset();
        void Clone([Out, MarshalAs(UnmanagedType.Interface)] out IEnumPortableDeviceObjectIDs ppenum);
        void Cancel();
    }

    [ComImport]
    [Guid("7f6d695c-03df-4439-a809-59266beee3a6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceProperties
    {
        void GetSupportedProperties(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceKeyCollection ppKeys);

        void GetPropertyAttributes(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In] ref PROPERTYKEY key,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppAttributes);

        void GetValues(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceKeyCollection pKeys,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppValues);

        void SetValues(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pValues,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppResults);

        void Delete(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceKeyCollection pKeys);

        void Cancel();
    }

    [ComImport]
    [Guid("fd8878ac-d841-4d17-891c-e6829cdb6934")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceResources
    {
        void GetSupportedResources(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceKeyCollection ppKeys);

        void GetResourceAttributes(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In] ref PROPERTYKEY key,
            [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppResourceAttributes);

        void GetStream(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In] ref PROPERTYKEY key,
            [In] uint dwMode,
            [In, Out] ref uint pdwOptimalBufferSize,
            [Out, MarshalAs(UnmanagedType.Interface)] out ComTypes.IStream ppStream);

        void Delete(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszObjectID,
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceKeyCollection pKeys);

        void Cancel();

        void CreateResource(
            [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pResourceAttributes,
            [Out, MarshalAs(UnmanagedType.Interface)] out ComTypes.IStream ppData,
            [In, Out] ref uint pdwOptimalWriteBufferSize,
            [In, Out, MarshalAs(UnmanagedType.LPWStr)] ref string ppszCookie);
    }

    [ComImport]
    [Guid("6848f6f2-3155-4f86-b6f5-263eeeab3143")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceValues
    {
        void GetCount([Out] out uint pcelt);
        void GetAt([In] uint index, [Out] out PROPERTYKEY pKey, [Out] out PROPVARIANT pValue);
        void SetValue([In] ref PROPERTYKEY key, [In] ref PROPVARIANT pValue);
        void GetValue([In] ref PROPERTYKEY key, [Out] out PROPVARIANT pValue);
        void SetStringValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.LPWStr)] string Value);
        void GetStringValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.LPWStr)] out string pValue);
        void SetUnsignedIntegerValue([In] ref PROPERTYKEY key, [In] uint Value);
        void GetUnsignedIntegerValue([In] ref PROPERTYKEY key, [Out] out uint pValue);
        void SetSignedIntegerValue([In] ref PROPERTYKEY key, [In] int Value);
        void GetSignedIntegerValue([In] ref PROPERTYKEY key, [Out] out int pValue);
        void SetUnsignedLargeIntegerValue([In] ref PROPERTYKEY key, [In] ulong Value);
        void GetUnsignedLargeIntegerValue([In] ref PROPERTYKEY key, [Out] out ulong pValue);
        void SetSignedLargeIntegerValue([In] ref PROPERTYKEY key, [In] long Value);
        void GetSignedLargeIntegerValue([In] ref PROPERTYKEY key, [Out] out long pValue);
        void SetFloatValue([In] ref PROPERTYKEY key, [In] float Value);
        void GetFloatValue([In] ref PROPERTYKEY key, [Out] out float pValue);
        void SetErrorValue([In] ref PROPERTYKEY key, [In] int Value);
        void GetErrorValue([In] ref PROPERTYKEY key, [Out] out int pValue);
        void SetKeyValue([In] ref PROPERTYKEY key, [In] ref PROPERTYKEY Value);
        void GetKeyValue([In] ref PROPERTYKEY key, [Out] out PROPERTYKEY pValue);
        void SetBoolValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.Bool)] bool Value);
        void GetBoolValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.Bool)] out bool pValue);
        void SetIUnknownValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.IUnknown)] object pValue);
        void GetIUnknownValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.IUnknown)] out object ppValue);
        void SetGuidValue([In] ref PROPERTYKEY key, [In] ref Guid Value);
        void GetGuidValue([In] ref PROPERTYKEY key, [Out] out Guid pValue);
        void SetBufferValue([In] ref PROPERTYKEY key, IntPtr pValue, uint cbValue);
        void GetBufferValue([In] ref PROPERTYKEY key, out IntPtr ppValue, out uint pcbValue);
        void SetIPortableDeviceValuesValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceValues pValue);
        void GetIPortableDeviceValuesValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceValues ppValue);
        void SetIPortableDevicePropVariantCollectionValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.Interface)] IPortableDevicePropVariantCollection pValue);
        void GetIPortableDevicePropVariantCollectionValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDevicePropVariantCollection ppValue);
        void SetIPortableDeviceKeyCollectionValue([In] ref PROPERTYKEY key, [In, MarshalAs(UnmanagedType.Interface)] IPortableDeviceKeyCollection pValue);
        void GetIPortableDeviceKeyCollectionValue([In] ref PROPERTYKEY key, [Out, MarshalAs(UnmanagedType.Interface)] out IPortableDeviceKeyCollection ppValue);
        void SetIPortableDeviceValuesCollectionValue([In] ref PROPERTYKEY key, IntPtr pValue);
        void GetIPortableDeviceValuesCollectionValue([In] ref PROPERTYKEY key, out IntPtr ppValue);
        void RemoveValue([In] ref PROPERTYKEY key);
        void CopyValuesFromPropertyStore(IntPtr pStore);
        void CopyValuesToPropertyStore(IntPtr pStore);
        void Clear();
    }

    [ComImport]
    [Guid("dada2357-e0ad-492e-98db-dd61c53ba353")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDeviceKeyCollection
    {
        void GetCount([Out] out uint pcElems);
        void GetAt([In] uint dwIndex, [Out] out PROPERTYKEY pKey);
        void Add([In] ref PROPERTYKEY key);
        void Clear();
        void RemoveAt([In] uint dwIndex);
    }

    [ComImport]
    [Guid("89b2e422-4f1b-4316-bcef-a44afea83eb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPortableDevicePropVariantCollection
    {
        void GetCount([Out] out uint pcElems);
        void GetAt([In] uint dwIndex, [Out] out PROPVARIANT pValue);
        void Add([In] ref PROPVARIANT pValue);
        void GetType([Out] out ushort pvt);
        void ChangeType([In] ushort vt);
        void Clear();
        void RemoveAt([In] uint dwIndex);
    }

    internal static class WpdComFactory
    {
        public static object Create(Guid clsid)
        {
            Type t = Type.GetTypeFromCLSID(clsid, true);
            return Activator.CreateInstance(t);
        }

        public static void SafeRelease(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj))
            {
                try
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
                catch
                {
                }
            }
        }
    }
}
