# MySQLDarkTheme - Professional Dark Theme Plugin for MySQL Workbench 8.0 (Windows)
# Installs into %APPDATA%\MySQL\Workbench\modules\mysqldarktheme_grt.py

import ctypes
from ctypes import wintypes
import os
import threading
import time
import traceback

from wb import DefineModule
import grt

ModuleInfo = DefineModule(
    name="MySQLDarkTheme",
    author="MySQLDarkTheme",
    version="1.0.0",
)

_INIT_LOCK = threading.Lock()
_INITIALIZED = False


def _get_base_dir():
    appdata = os.environ.get("APPDATA", "")
    if not appdata:
        appdata = os.path.join(os.path.expanduser("~"), "AppData", "Roaming")
    return os.path.join(appdata, "MySQL", "Workbench", "mysqldarktheme")


def _log(msg):
    try:
        base_dir = _get_base_dir()
        if not os.path.isdir(base_dir):
            os.makedirs(base_dir)
        log_path = os.path.join(base_dir, "mysqldarktheme.log")
        ts = time.strftime("%Y-%m-%d %H:%M:%S")
        with open(log_path, "a", encoding="utf-8") as f:
            f.write("[%s] [PY] %s\n" % (ts, msg))
    except Exception:
        pass


class _GUID(ctypes.Structure):
    _fields_ = [
        ("Data1", wintypes.DWORD),
        ("Data2", wintypes.WORD),
        ("Data3", wintypes.WORD),
        ("Data4", ctypes.c_ubyte * 8),
    ]

    @classmethod
    def from_str(cls, s):
        s = s.strip("{}").replace("-", "")
        d1 = int(s[0:8], 16)
        d2 = int(s[8:12], 16)
        d3 = int(s[12:16], 16)
        d4 = (ctypes.c_ubyte * 8)(*[int(s[16 + i * 2 : 18 + i * 2], 16) for i in range(8)])
        return cls(d1, d2, d3, d4)


_CLSID_CLR_META_HOST = _GUID.from_str("9280188D-0E8E-4867-B30C-7FA83884E8DE")
_IID_ICLR_META_HOST = _GUID.from_str("D332DB9E-B9B3-4125-8207-A14884F53216")
_IID_ICLR_RUNTIME_INFO = _GUID.from_str("BD39D1D2-BA2F-486A-89B0-B4B0CB466891")
_CLSID_CLR_RUNTIME_HOST = _GUID.from_str("90F1A06E-7712-4762-86B5-7A5EBA6BDB02")
_IID_ICLR_RUNTIME_HOST = _GUID.from_str("90F1A06C-7712-4762-86B5-7A5EBA6BDB02")


def _com_vtable_fn(com_ptr, slot, restype, *argtypes):
    vtable = ctypes.cast(com_ptr, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p))).contents
    fn_addr = vtable[slot]
    proto = ctypes.WINFUNCTYPE(restype, ctypes.c_void_p, *argtypes)
    return proto(fn_addr)


def _com_release(com_ptr):
    if com_ptr:
        try:
            rel = _com_vtable_fn(com_ptr, 2, wintypes.ULONG)
            rel(com_ptr)
        except Exception:
            pass


def _invoke_clr(method_name, arg=""):
    base_dir = _get_base_dir()
    dll_path = os.path.join(base_dir, "MySQLDarkTheme.Engine.dll")
    if not os.path.isfile(dll_path):
        _log("Engine DLL not found at: %s" % dll_path)
        return -1

    mscoree = ctypes.WinDLL("mscoree.dll")
    clr_create_instance = mscoree.CLRCreateInstance
    clr_create_instance.argtypes = [
        ctypes.POINTER(_GUID),
        ctypes.POINTER(_GUID),
        ctypes.POINTER(ctypes.c_void_p),
    ]
    clr_create_instance.restype = ctypes.HRESULT

    meta_host = ctypes.c_void_p()
    runtime_info = ctypes.c_void_p()
    runtime_host = ctypes.c_void_p()

    try:
        hr = clr_create_instance(
            ctypes.byref(_CLSID_CLR_META_HOST),
            ctypes.byref(_IID_ICLR_META_HOST),
            ctypes.byref(meta_host),
        )
        if hr < 0 or not meta_host:
            _log("CLRCreateInstance failed: 0x%08X" % (hr & 0xFFFFFFFF))
            return hr

        # ICLRMetaHost::GetRuntime (slot 3)
        get_runtime = _com_vtable_fn(
            meta_host, 3, ctypes.HRESULT,
            wintypes.LPCWSTR, ctypes.POINTER(_GUID), ctypes.POINTER(ctypes.c_void_p)
        )
        hr = get_runtime(
            meta_host,
            "v4.0.30319",
            ctypes.byref(_IID_ICLR_RUNTIME_INFO),
            ctypes.byref(runtime_info),
        )
        if hr < 0 or not runtime_info:
            _log("GetRuntime(v4.0.30319) failed: 0x%08X" % (hr & 0xFFFFFFFF))
            return hr

        # ICLRRuntimeInfo::IsLoaded (slot 5)
        is_loaded = _com_vtable_fn(
            runtime_info, 5, ctypes.HRESULT,
            wintypes.HANDLE, ctypes.POINTER(wintypes.BOOL)
        )
        loaded = wintypes.BOOL(0)
        kernel32 = ctypes.WinDLL("kernel32.dll")
        proc_handle = kernel32.GetCurrentProcess()
        is_loaded(runtime_info, proc_handle, ctypes.byref(loaded))

        # ICLRRuntimeInfo::GetInterface (slot 9)
        get_interface = _com_vtable_fn(
            runtime_info, 9, ctypes.HRESULT,
            ctypes.POINTER(_GUID), ctypes.POINTER(_GUID), ctypes.POINTER(ctypes.c_void_p)
        )
        hr = get_interface(
            runtime_info,
            ctypes.byref(_CLSID_CLR_RUNTIME_HOST),
            ctypes.byref(_IID_ICLR_RUNTIME_HOST),
            ctypes.byref(runtime_host),
        )
        if hr < 0 or not runtime_host:
            _log("GetInterface(ICLRRuntimeHost) failed: 0x%08X" % (hr & 0xFFFFFFFF))
            return hr

        if not loaded.value:
            start_fn = _com_vtable_fn(runtime_host, 3, ctypes.HRESULT)
            start_fn(runtime_host)

        # ICLRRuntimeHost::ExecuteInDefaultAppDomain (slot 11)
        exec_fn = _com_vtable_fn(
            runtime_host, 11, ctypes.HRESULT,
            wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.LPCWSTR,
            ctypes.POINTER(wintypes.DWORD)
        )
        ret_val = wintypes.DWORD(0)
        hr = exec_fn(
            runtime_host,
            dll_path,
            "MySQLDarkTheme.Engine.Bootstrap",
            method_name,
            arg if arg is not None else "",
            ctypes.byref(ret_val),
        )
        if hr < 0:
            _log("ExecuteInDefaultAppDomain(%s) failed: 0x%08X" % (method_name, hr & 0xFFFFFFFF))
            return hr

        _log("Invoked %s -> ret=%d" % (method_name, ret_val.value))
        return int(ret_val.value)
    except Exception:
        _log("Exception in _invoke_clr(%s):\n%s" % (method_name, traceback.format_exc()))
        return -1
    finally:
        _com_release(runtime_host)
        _com_release(runtime_info)
        _com_release(meta_host)


def _auto_initialize():
    global _INITIALIZED
    with _INIT_LOCK:
        if _INITIALIZED:
            return
        _INITIALIZED = True
    try:
        _log("Auto-initializing MySQLDarkTheme...")
        _invoke_clr("Initialize", _get_base_dir())
    except Exception:
        _log("Auto-initialize exception:\n%s" % traceback.format_exc())


def _register_startup_hook():
    try:
        from workbench.notifications import nc
        def _on_app_started(name, sender, args):
            _auto_initialize()
        nc.add_observer(_on_app_started, "GRNAppStarted")
    except Exception:
        pass

    # Also schedule a short timer so it works even if GRNAppStarted already fired
    t = threading.Timer(0.4, _auto_initialize)
    t.daemon = True
    t.start()


@ModuleInfo.plugin(
    "mysqldarktheme.toggle",
    caption="MySQLDarkTheme: Toggle Dark Mode",
    input=[],
    pluginMenu="SQL/Utilities",
    accessibilityName="Toggle MySQLDarkTheme Dark Mode",
)
@ModuleInfo.export(grt.INT)
def toggleDarkMode():
    _auto_initialize()
    _invoke_clr("ToggleDarkMode", _get_base_dir())
    return 0


@ModuleInfo.plugin(
    "mysqldarktheme.settings",
    caption="MySQLDarkTheme: Theme Settings...",
    input=[],
    pluginMenu="SQL/Utilities",
    accessibilityName="Open MySQLDarkTheme Settings",
)
@ModuleInfo.export(grt.INT)
def openThemeSettings():
    _auto_initialize()
    _invoke_clr("OpenSettings", _get_base_dir())
    return 0


@ModuleInfo.plugin(
    "mysqldarktheme.reload",
    caption="MySQLDarkTheme: Reload Theme",
    input=[],
    pluginMenu="SQL/Utilities",
    accessibilityName="Reload MySQLDarkTheme",
)
@ModuleInfo.export(grt.INT)
def reloadTheme():
    _auto_initialize()
    _invoke_clr("ReloadTheme", _get_base_dir())
    return 0


_register_startup_hook()
