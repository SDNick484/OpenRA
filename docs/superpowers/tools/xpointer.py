"""Move the X pointer to an absolute position on the root window of $DISPLAY, and optionally click there.
Usage: xpointer.py X Y [click]"""
import ctypes
import ctypes.util
import os
import sys

x, y = int(sys.argv[1]), int(sys.argv[2])
x11 = ctypes.CDLL(ctypes.util.find_library("X11") or "libX11.so.6")
x11.XOpenDisplay.restype = ctypes.c_void_p
x11.XOpenDisplay.argtypes = [ctypes.c_char_p]
x11.XDefaultRootWindow.restype = ctypes.c_ulong
x11.XDefaultRootWindow.argtypes = [ctypes.c_void_p]
x11.XWarpPointer.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_ulong, ctypes.c_int, ctypes.c_int,
                             ctypes.c_uint, ctypes.c_uint, ctypes.c_int, ctypes.c_int]
x11.XSync.argtypes = [ctypes.c_void_p, ctypes.c_int]
x11.XCloseDisplay.argtypes = [ctypes.c_void_p]

dpy = x11.XOpenDisplay(os.environ["DISPLAY"].encode())
if not dpy:
    sys.exit("cannot open display " + os.environ["DISPLAY"])
x11.XWarpPointer(dpy, 0, x11.XDefaultRootWindow(dpy), 0, 0, 0, 0, x, y)
x11.XSync(dpy, 0)
if len(sys.argv) > 3 and sys.argv[3] == "click":
    import time
    xtst = ctypes.CDLL(ctypes.util.find_library("Xtst") or "libXtst.so.6")
    xtst.XTestFakeButtonEvent.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_int, ctypes.c_ulong]
    time.sleep(0.2)
    xtst.XTestFakeButtonEvent(dpy, 1, 1, 0)
    x11.XSync(dpy, 0)
    time.sleep(0.1)
    xtst.XTestFakeButtonEvent(dpy, 1, 0, 0)
    x11.XSync(dpy, 0)
x11.XCloseDisplay(dpy)
