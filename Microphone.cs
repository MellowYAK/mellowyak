// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static class MicrophoneCapture {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Caps {public ushort manufacturer,product;public uint version;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;public uint formats;public ushort channels,reserved;}
    [StructLayout(LayoutKind.Sequential)]
    struct Format {public ushort tag,channels;public uint rate,bytesPerSecond;public ushort blockAlign,bits,extra;}
    [StructLayout(LayoutKind.Sequential)]
    struct Header {public IntPtr data;public uint length,recorded;public IntPtr user;public uint flags,loops;public IntPtr next,reserved;}
    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll",CharSet=CharSet.Unicode,EntryPoint="waveInGetDevCapsW")] static extern uint waveInGetDevCaps(uint id,out Caps caps,uint size);
    [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr handle,uint id,ref Format format,IntPtr callback,IntPtr user,uint flags);
    [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr handle,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr handle,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr handle,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr handle);
    public sealed class Device {public uint Id;public string Name;public override string ToString(){return Name;}}
    public static Device[] Devices(){
        var result=new System.Collections.Generic.List<Device>();
        for(uint id=0;id<waveInGetNumDevs();id++){Caps caps;if(waveInGetDevCaps(id,out caps,(uint)Marshal.SizeOf(typeof(Caps)))==0)result.Add(new Device{Id=id,Name=caps.name});}
        return result.ToArray();
    }
    public static void PlayListenCue(){
        const int rate=24000,count=2880;
        using(var wave=new MemoryStream()){
            using(var writer=new BinaryWriter(wave,System.Text.Encoding.UTF8,true)){
                writer.Write(new[]{'R','I','F','F'});writer.Write(36+count*2);writer.Write(new[]{'W','A','V','E'});
                writer.Write(new[]{'f','m','t',' '});writer.Write(16);writer.Write((short)1);writer.Write((short)1);
                writer.Write(rate);writer.Write(rate*2);writer.Write((short)2);writer.Write((short)16);
                writer.Write(new[]{'d','a','t','a'});writer.Write(count*2);
                for(int i=0;i<count;i++){
                    double t=(double)i/rate, envelope=Math.Sin(Math.PI*i/(count-1));
                    double tone=Math.Sin(2*Math.PI*(660*t+550*t*t));
                    writer.Write((short)(tone*envelope*3500));
                }
                writer.Flush();
            }
            wave.Position=0;using(var player=new System.Media.SoundPlayer(wave))player.PlaySync();
        }
    }
    public static byte[] Record(uint deviceId,int milliseconds,double gain,Action<double> level,CancellationToken cancel,bool stopAfterSilence=false,Action started=null,Func<bool> finished=null,Action<byte[],bool> along=null,int hush=1200,int patience=0){
        var format=new Format {tag=1,channels=1,rate=16000,bytesPerSecond=32000,blockAlign=2,bits=16,extra=0};
        var size=(uint)Marshal.SizeOf(typeof(Header));
        var buffers=new IntPtr[4];var data=new IntPtr[4];
        IntPtr input=IntPtr.Zero;
        using(var signal=new AutoResetEvent(false))using(var samples=new MemoryStream()){
            try{
                if(waveInOpen(out input,deviceId,ref format,signal.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000)!=0)throw new IOException("microphone_open");
                for(int i=0;i<buffers.Length;i++){
                    data[i]=Marshal.AllocHGlobal(3200);buffers[i]=Marshal.AllocHGlobal((int)size);
                    Marshal.StructureToPtr(new Header {data=data[i],length=3200},buffers[i],false);
                    if(waveInPrepareHeader(input,buffers[i],size)!=0 || waveInAddBuffer(input,buffers[i],size)!=0)throw new IOException("microphone_buffer");
                }
                if(waveInStart(input)!=0)throw new IOException("microphone_start");
                if(started!=null)started();
                var end=DateTime.UtcNow.AddMilliseconds(milliseconds);
                bool heard=false,rested=false;double loudest=0;DateTime lastVoice=DateTime.UtcNow,opened=lastVoice,told=lastVoice,toldVoice=DateTime.MinValue;
                while(DateTime.UtcNow<end && !cancel.IsCancellationRequested){
                    signal.WaitOne(80);
                    for(int i=0;i<buffers.Length;i++){
                        var header=(Header)Marshal.PtrToStructure(buffers[i],typeof(Header));
                        if((header.flags&1)==0)continue;
                        int count=(int)Math.Min(header.recorded,header.length)&~1;
                        if(count>0){
                            var block=new byte[count];Marshal.Copy(data[i],block,0,count);
                            double sum=0;
                            for(int p=0;p<count;p+=2){int sample=(short)(block[p]|block[p+1]<<8);sample=(int)Math.Max(-32768,Math.Min(32767,sample*gain));sum+=sample*sample;block[p]=(byte)sample;block[p+1]=(byte)(sample>>8);}
                            double rms=Math.Sqrt(sum/(count/2));
                            samples.Write(block,0,count);if(level!=null)level(Math.Min(1,rms/12000));
                            // Steady background noise is quieter than the voice and must not keep the recording open.
                            loudest=Math.Max(loudest,rms);
                            if(rms>Math.Max(450,loudest*0.12)){heard=true;lastVoice=DateTime.UtcNow;}
                        }
                        waveInUnprepareHeader(input,buffers[i],size);
                        Marshal.StructureToPtr(new Header {data=data[i],length=3200},buffers[i],false);
                        if(waveInPrepareHeader(input,buffers[i],size)!=0 || waveInAddBuffer(input,buffers[i],size)!=0)throw new IOException("microphone_buffer");
                    }
                    if(finished!=null && finished())break;
                    var now=DateTime.UtcNow;double still=(now-lastVoice).TotalMilliseconds;
                    if(along!=null && heard && (lastVoice>toldVoice && ((now-told).TotalMilliseconds>=900 || still>=300) || still>=300 && !rested)){
                        told=now;toldVoice=lastVoice;rested=still>=300;along(Wave(samples.ToArray()),rested);
                    }
                    if(stopAfterSilence && heard && still>=hush)break;
                    if(patience>0 && !heard && (now-opened).TotalMilliseconds>patience)break;
                }
                if(along!=null && rested && lastVoice<=toldVoice)along(null,true); // The last piece already held everything that was said.
                return Wave(samples.ToArray());
            }finally{
                if(input!=IntPtr.Zero){waveInReset(input);for(int i=0;i<buffers.Length;i++)if(buffers[i]!=IntPtr.Zero)waveInUnprepareHeader(input,buffers[i],size);waveInClose(input);}
                for(int i=0;i<buffers.Length;i++){if(buffers[i]!=IntPtr.Zero)Marshal.FreeHGlobal(buffers[i]);if(data[i]!=IntPtr.Zero)Marshal.FreeHGlobal(data[i]);}
            }
        }
    }
    static byte[] Wave(byte[] pcm){
        using(var wave=new MemoryStream())using(var writer=new BinaryWriter(wave)){
                    writer.Write(new[]{'R','I','F','F'});writer.Write(36+pcm.Length);writer.Write(new[]{'W','A','V','E'});writer.Write(new[]{'f','m','t',' '});writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);writer.Write((short)2);writer.Write((short)16);writer.Write(new[]{'d','a','t','a'});writer.Write(pcm.Length);writer.Write(pcm);writer.Flush();return wave.ToArray();
                }
    }
}
