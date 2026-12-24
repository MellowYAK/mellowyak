# User-facing text must use translation keys only, including English. Edit language resources first.
"""Bounded Windows Graphics Capture of one authorized window into memory."""
import ctypes as c
import threading
import time
import uuid

P=c.c_void_p
I=c.c_int32
U=c.c_uint32
H=c.c_int32


class Guid(c.Structure):
    _fields_=[("data",c.c_ubyte*16)]

    @classmethod
    def parse(cls,value):
        return cls((c.c_ubyte*16).from_buffer_copy(uuid.UUID(value).bytes_le))


class Size(c.Structure):
    _fields_=[("width",I),("height",I)]


class Sample(c.Structure):
    _fields_=[("count",U),("quality",U)]


class TextureDesc(c.Structure):
    _fields_=[("width",U),("height",U),("mips",U),("array",U),("format",U),
              ("sample",Sample),("usage",U),("bind",U),("cpu",U),("misc",U)]


class Mapped(c.Structure):
    _fields_=[("data",P),("pitch",U),("depth",U)]


def checked(hr):
    if hr<0:
        raise OSError("Windows graphics capture unavailable")


def method(ptr,index,result,*args):
    if not ptr:
        raise OSError("Missing graphics interface")
    table=c.cast(ptr,c.POINTER(c.POINTER(P))).contents
    return c.WINFUNCTYPE(result,P,*args)(table[index])


def query(ptr,iid):
    out=P();guid=Guid.parse(iid)
    checked(method(ptr,0,H,c.POINTER(Guid),c.POINTER(P))(ptr,c.byref(guid),c.byref(out)))
    return out


_device=None
_device_lock=threading.Lock()

def capture_window(hwnd,cancel):
    """Return target pixels only. The caller validates identity, visibility and coordinates."""
    global _device
    with _device_lock:
        reused=_device is not None
        try:return capture_once(hwnd,cancel)
        except OSError:
            # The graphics device may have been reset, for example after sleep. The old one is left alone.
            _device=None
            if not reused:raise
        return capture_once(hwnd,cancel)

def capture_once(hwnd,cancel):
    global _device
    from PIL import Image
    combase=c.WinDLL("combase");d3d=c.WinDLL("d3d11")
    combase.RoInitialize.argtypes=[U];combase.RoInitialize.restype=H
    combase.WindowsCreateString.argtypes=[c.c_wchar_p,U,c.POINTER(P)];combase.WindowsCreateString.restype=H
    combase.WindowsDeleteString.argtypes=[P]
    combase.RoGetActivationFactory.argtypes=[P,c.POINTER(Guid),c.POINTER(P)];combase.RoGetActivationFactory.restype=H
    d3d.D3D11CreateDevice.argtypes=[P,U,P,U,P,U,U,c.POINTER(P),P,c.POINTER(P)]
    d3d.D3D11CreateDevice.restype=H
    d3d.CreateDirect3D11DeviceFromDXGIDevice.argtypes=[P,c.POINTER(P)]
    d3d.CreateDirect3D11DeviceFromDXGIDevice.restype=H
    resources=[];closables=[];initialized=False
    def keep(p):
        if p:resources.append(p)
        return p
    def factory(name,iid):
        s=P();out=P();g=Guid.parse(iid)
        checked(combase.WindowsCreateString(name,len(name),c.byref(s)))
        try:checked(combase.RoGetActivationFactory(s,c.byref(g),c.byref(out)))
        finally:combase.WindowsDeleteString(s)
        return keep(out)
    try:
        hr=combase.RoInitialize(1)
        if hr>=0:initialized=True
        elif hr != -2147417850:checked(hr)  # Existing single-thread apartment.
        interop=factory("Windows.Graphics.Capture.GraphicsCaptureItem","3628e81b-3cac-4c60-b7f4-23ce0e0c3356")
        item=P();iid=Guid.parse("79c3f95b-31f7-4ec2-a464-632ef5d30760")
        checked(method(interop,3,H,P,c.POINTER(Guid),c.POINTER(P))(interop,P(hwnd),c.byref(iid),c.byref(item)))
        keep(item)
        size=Size()
        checked(method(item,7,H,c.POINTER(Size))(item,c.byref(size)))
        if not (0<size.width<=8192 and 0<size.height<=8192 and size.width*size.height<=50000000):
            raise OSError("Invalid capture size")
        if _device is None:
            # Creating the device takes most of the time of a picture, so it is kept for the next one.
            usage=P();checked(c.WinDLL("ole32").CoIncrementMTAUsage(c.byref(usage)))
            device=P();context=P()
            checked(d3d.D3D11CreateDevice(None,1,None,0x20,None,0,7,c.byref(device),None,c.byref(context)))
            dxgi=keep(query(device,"54ec77fa-1377-44e6-8c32-88fd5f44c84c"))
            win_device=P()
            checked(d3d.CreateDirect3D11DeviceFromDXGIDevice(dxgi,c.byref(win_device)))
            _device=(device,context,win_device)
        device,context,win_device=_device
        statics=factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool","589b103f-6bbc-5df5-a991-02e28b3b66d5")
        pool=P()
        checked(method(statics,6,H,P,I,I,Size,c.POINTER(P))(statics,win_device,87,2,size,c.byref(pool)))
        keep(pool);closables.append(pool)
        session=P()
        checked(method(pool,10,H,P,c.POINTER(P))(pool,item,c.byref(session)))
        keep(session);closables.append(session)
        checked(method(session,6,H)(session))
        deadline=time.monotonic()+2.5
        frame=P()
        while time.monotonic()<deadline:
            cancel()
            checked(method(pool,7,H,c.POINTER(P))(pool,c.byref(frame)))
            if frame:break
            time.sleep(.025)
        if not frame:raise OSError("Capture frame unavailable")
        keep(frame);closables.append(frame)
        actual=Size()
        checked(method(frame,8,H,c.POINTER(Size))(frame,c.byref(actual)))
        if (actual.width,actual.height)!=(size.width,size.height):raise OSError("Capture size changed")
        surface=P()
        checked(method(frame,6,H,c.POINTER(P))(frame,c.byref(surface)))
        keep(surface)
        access=keep(query(surface,"a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"))
        texture=P();texture_iid=Guid.parse("6f15aaf2-d208-4e89-9ab4-489535d34f9c")
        checked(method(access,3,H,c.POINTER(Guid),c.POINTER(P))(access,c.byref(texture_iid),c.byref(texture)))
        keep(texture)
        desc=TextureDesc()
        method(texture,10,None,c.POINTER(TextureDesc))(texture,c.byref(desc))
        if (desc.width,desc.height)!=(size.width,size.height) or desc.format!=87 or desc.sample.count!=1:
            raise OSError("Unsupported capture texture")
        desc.usage=3;desc.bind=0;desc.cpu=0x20000;desc.misc=0
        staging=P()
        checked(method(device,5,H,c.POINTER(TextureDesc),P,c.POINTER(P))(device,c.byref(desc),None,c.byref(staging)))
        keep(staging)
        method(context,47,None,P,P)(context,staging,texture)
        mapped=Mapped()
        checked(method(context,14,H,P,U,I,U,c.POINTER(Mapped))(context,staging,0,1,0,c.byref(mapped)))
        try:
            if not mapped.data or mapped.pitch<size.width*4:raise OSError("Invalid capture mapping")
            data=c.string_at(mapped.data,mapped.pitch*size.height)
            return Image.frombytes("RGB",(size.width,size.height),data,"raw","BGRX",mapped.pitch,1)
        finally:method(context,15,None,P,U)(context,staging,0)
    finally:
        for p in reversed(closables):
            try:
                closed=query(p,"30d5a829-7fa4-4026-83bb-d75bae4ea99e")
                try:method(closed,6,H)(closed)
                finally:method(closed,2,U)(closed)
            except OSError:pass
        for p in reversed(resources):method(p,2,U)(p)
        if initialized:combase.RoUninitialize()
