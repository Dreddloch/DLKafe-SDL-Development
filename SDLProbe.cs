using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

public static class SDLProbe {
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Int0();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Ptr0();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Void0();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Init(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Hint([MarshalAs(UnmanagedType.LPStr)] string key,[MarshalAs(UnmanagedType.LPStr)] string value,int priority);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Window([MarshalAs(UnmanagedType.LPStr)] string title,int w,int h,ulong flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Poll(IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr List(out int n);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Open(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Name(IntPtr joy);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ushort UShort(IntPtr joy);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Count(IntPtr joy);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate short Axis(IntPtr joy,int axis);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Button(IntPtr joy,int button);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Free(IntPtr ptr);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void LogOutput(IntPtr data,int category,int priority,IntPtr message);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetLogOutput(LogOutput callback,IntPtr data);
    static T Load<T>(IntPtr h,string n) where T:class {
        IntPtr p=GetProcAddress(h,n);
        if(p==IntPtr.Zero) throw new Exception("Missing SDL export: "+n);
        return Marshal.GetDelegateForFunctionPointer(p,typeof(T)) as T;
    }
    static string Utf8(IntPtr ptr) {
        if(ptr==IntPtr.Zero)return "";
        int n=0;while(Marshal.ReadByte(ptr,n)!=0 && n<16384)n++;
        byte[] b=new byte[n];Marshal.Copy(ptr,b,0,n);return Encoding.UTF8.GetString(b);
    }
    static string Csv(string s){return "\""+(s??"").Replace("\"","\"\"")+"\"";}
    static string F(double d){return d.ToString("F4",CultureInfo.InvariantCulture);}
    static double Ms(long t){return t*1000.0/Stopwatch.Frequency;}
    sealed class Stat {
        public long N,Over11,Over40,Over90;public double Total,Max;
        public long[] Buckets=new long[8];
        public void Add(double x){N++;Total+=x;if(x>Max)Max=x;if(x>=1000.0/90)Over11++;if(x>=40)Over40++;if(x>=90)Over90++;int i=x<.1?0:x<.5?1:x<1?2:x<2?3:x<5?4:x<1000.0/90?5:x<40?6:7;Buckets[i]++;}
        public string Line(string n){return n+","+N+","+F(N==0?0:Total/N)+","+F(Max)+","+Over11+","+Over40+","+Over90+","+String.Join(",",Array.ConvertAll(Buckets,x=>x.ToString(CultureInfo.InvariantCulture)));}
    }
    [StructLayout(LayoutKind.Sequential)] struct SdlGuid { public ulong A,B; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate SdlGuid GetGuid(IntPtr joy);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void GuidString(SdlGuid guid,IntPtr buf,int size);
    static string GuidText(GetGuid get,GuidString format,IntPtr joy){IntPtr b=Marshal.AllocHGlobal(33);try{format(get(joy),b,33);return Utf8(b);}finally{Marshal.FreeHGlobal(b);}}
    sealed class Dev {public string Guid;public int Index;public IntPtr Ptr;public int Axes,Buttons;public short[] A;public byte[] B;public long AxisChanges,ButtonChanges;public string Name;public ushort Vid,Pid;}
    public static void Run(string dll,string dir,int seconds,bool async,bool startupOnly) {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        IntPtr h=LoadLibraryEx(dll,IntPtr.Zero,0x1100); // DLL directory and default safe search paths
        if(h==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"LoadLibraryEx: "+dll);
        IntPtr win=IntPtr.Zero,ev=IntPtr.Zero;bool initialized=false,timer=false;
        Void0 quit=null;Free destroy=null,close=null;
        Dictionary<uint,Dev> devs=new Dictionary<uint,Dev>();
        LogOutput logger=null;
        try {
            SetLogOutput setLogger=Load<SetLogOutput>(h,"SDL_SetLogOutputFunction");
            logger=delegate(IntPtr data,int category,int priority,IntPtr message) {
                try {
                    string msg=Utf8(message);
                    if((msg.StartsWith("DLKafe DInput") || msg.StartsWith("DLKafe startup"))) File.AppendAllText(Path.Combine(dir,"native_trace.txt"),DateTime.UtcNow.ToString("o")+" "+msg+Environment.NewLine);
                } catch {}
            };
            setLogger(logger,IntPtr.Zero);
            Int0 ver=Load<Int0>(h,"SDL_GetVersion");Ptr0 rev=Load<Ptr0>(h,"SDL_GetRevision"),err=Load<Ptr0>(h,"SDL_GetError");
            Hint hint=Load<Hint>(h,"SDL_SetHintWithPriority"); Init init=Load<Init>(h,"SDL_Init"),initSub=Load<Init>(h,"SDL_InitSubSystem");quit=Load<Void0>(h,"SDL_Quit");
            Window window=Load<Window>(h,"SDL_CreateWindow");destroy=Load<Free>(h,"SDL_DestroyWindow");Poll poll=Load<Poll>(h,"SDL_PollEvent");
            List list=Load<List>(h,"SDL_GetJoysticks");Free free=Load<Free>(h,"SDL_free");Open open=Load<Open>(h,"SDL_OpenJoystick");close=Load<Free>(h,"SDL_CloseJoystick");
            GetGuid guid=Load<GetGuid>(h,"SDL_GetJoystickGUID"); GuidString guidString=Load<GuidString>(h,"SDL_GUIDToString");
            Name getName=Load<Name>(h,"SDL_GetJoystickName");UShort vid=Load<UShort>(h,"SDL_GetJoystickVendor"),pid=Load<UShort>(h,"SDL_GetJoystickProduct");
            Count axes=Load<Count>(h,"SDL_GetNumJoystickAxes"),buttons=Load<Count>(h,"SDL_GetNumJoystickButtons");
            Axis axis=Load<Axis>(h,"SDL_GetJoystickAxis");Button button=Load<Button>(h,"SDL_GetJoystickButton");
            int version=ver();string revision=Utf8(rev());
            byte set=hint("SDL_JOYSTICK_ASYNC",async?"1":"0",2);
            if(set==0)throw new Exception("Unable to set SDL_JOYSTICK_ASYNC");
            byte bg=hint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS","1",2);
            if(bg==0)throw new Exception("Unable to enable background joystick events");
            File.WriteAllText(Path.Combine(dir,"runtime.txt"),"SDL version code: "+version+"\r\nSDL revision: "+revision+"\r\nAsync requested: "+async+"\r\nAsync hint set: "+set+" (acceptance alone does not establish support)\r\nBackground hint set: "+bg+"\r\nDLL: "+dll+"\r\n");
            if((Path.GetFileName(dir)=="A_Build15" || Path.GetFileName(dir)=="B_Stock3420") && version!=3004020)throw new Exception("Selected baseline is not SDL 3.4.20: version "+version);
            
            timer=timeBeginPeriod(1)==0;
            if(init(0x20u)==0)throw new Exception("SDL_Init video: "+Utf8(err()));initialized=true;
            win=window("SDL input diagnostic - hidden",320,200,8);if(win==IntPtr.Zero)throw new Exception("SDL_CreateWindow: "+Utf8(err()));
            long t=Stopwatch.GetTimestamp();
            if(initSub(0x200u|0x2000u)==0)throw new Exception("SDL_InitSubSystem joystick: "+Utf8(err()));
            double initMs=Ms(Stopwatch.GetTimestamp()-t);
            int immediateCount;
            IntPtr immediateIds=list(out immediateCount); // Exactly one initial scan before polling or sleeping.
            if(immediateIds==IntPtr.Zero)throw new Exception("Initial SDL_GetJoysticks: "+Utf8(err()));
            try {
                if(immediateCount<0 || immediateCount>10000)throw new Exception("Invalid initial device count");
                using(StreamWriter w=new StreamWriter(Path.Combine(dir,"startup.csv"))) {
                    w.WriteLine("id,name,vid,pid,axes,buttons,guid,opened");
                    for(int i=0;i<immediateCount;i++) {
                        uint id=unchecked((uint)Marshal.ReadInt32(immediateIds,4*i));
                        IntPtr joy=open(id);
                        if(joy==IntPtr.Zero){w.WriteLine(id+","+Csv(Utf8(err()))+",,,,,,False");continue;}
                        Dev d=new Dev();d.Ptr=joy;devs.Add(id,d);
                        d.Guid=GuidText(guid,guidString,joy);d.Index=i;d.Name=Utf8(getName(joy));d.Vid=vid(joy);d.Pid=pid(joy);d.Axes=axes(joy);d.Buttons=buttons(joy);
                        if(d.Axes<0||d.Axes>1024||d.Buttons<0||d.Buttons>4096)throw new Exception("Invalid initial device capabilities");
                        d.A=new short[d.Axes];d.B=new byte[d.Buttons];
                        for(int j=0;j<d.Axes;j++)d.A[j]=axis(joy,j);
                        for(int j=0;j<d.Buttons;j++)d.B[j]=button(joy,j);
                        w.WriteLine(id+","+Csv(d.Name)+",0x"+d.Vid.ToString("X4")+",0x"+d.Pid.ToString("X4")+","+d.Axes+","+d.Buttons+","+d.Guid+",True");
                    }
                }
            } finally {free(immediateIds);}
            File.AppendAllText(Path.Combine(dir,"runtime.txt"),"Joystick init ms: "+F(initMs)+"\r\nImmediate enumeration count: "+immediateCount+"\r\n");
            if(startupOnly)return;
            ev=Marshal.AllocHGlobal(128); // SDL3 SDL_Event ABI is 128 bytes
            Stat pollStat=new Stat(),pumpStat=new Stat(),readStat=new Stat(),listStat=new Stat();
            Dictionary<uint,long> eventCounts=new Dictionary<uint,long>();
            Stopwatch clock=Stopwatch.StartNew();double nextScan=0,nextFlush=0;long loops=0,cap=0;
            using(StreamWriter input=new StreamWriter(Path.Combine(dir,"input_events.csv")))
            using(StreamWriter changes=new StreamWriter(Path.Combine(dir,"devices.csv")))
            using(StreamWriter spikes=new StreamWriter(Path.Combine(dir,"spikes.csv")))
            using(StreamWriter timeline=new StreamWriter(Path.Combine(dir,"intervals.csv"))) {
                input.WriteLine("elapsed_ms,event_type,instance_id,control_index,value");
                changes.WriteLine("elapsed_ms,action,id,name,vid,pid,axes,buttons,axis_changes,button_changes,guid,enumeration_index");
                spikes.WriteLine("elapsed_ms,operation,duration_ms,event_type,returned_event");
                timeline.WriteLine("elapsed_ms,poll_calls,poll_max_ms,poll_ge_frame,pump_max_ms,connected");
                foreach(uint id in devs.Keys)LogDev(changes,clock,"OPEN",id,devs[id]);
                Stat interval=new Stat(),intervalPump=new Stat();
                while(clock.Elapsed.TotalSeconds<seconds) {
                    long pStart=Stopwatch.GetTimestamp();
                    for(int i=0;i<256;i++){
                        long start=Stopwatch.GetTimestamp();bool got=poll(ev)!=0;double dt=Ms(Stopwatch.GetTimestamp()-start);
                        pollStat.Add(dt);interval.Add(dt);uint et=got?unchecked((uint)Marshal.ReadInt32(ev)):0;
                        if(dt>=1000.0/90)spikes.WriteLine(F(clock.Elapsed.TotalMilliseconds)+",SDL_PollEvent,"+F(dt)+",0x"+et.ToString("X")+","+(got?1:0));
                        if(!got)break;
                        if(et==0x600 || et==0x603 || et==0x604) {
                            uint which=unchecked((uint)Marshal.ReadInt32(ev,16));
                            int control=Marshal.ReadByte(ev,20);
                            int value=et==0x600?Marshal.ReadInt16(ev,24):(et==0x603?1:0);
                            input.WriteLine(F(clock.Elapsed.TotalMilliseconds)+",0x"+et.ToString("X")+","+which+","+control+","+value);
                        }
                        long ec;eventCounts.TryGetValue(et,out ec);eventCounts[et]=ec+1;if(i==255)cap++;
                    }
                    double pd=Ms(Stopwatch.GetTimestamp()-pStart);pumpStat.Add(pd);intervalPump.Add(pd);loops++;
                    if(clock.Elapsed.TotalSeconds>=nextScan){
                        nextScan=clock.Elapsed.TotalSeconds+1;int n;long start=Stopwatch.GetTimestamp();IntPtr ids=list(out n);double dt=Ms(Stopwatch.GetTimestamp()-start);listStat.Add(dt);
                        if(dt>=1000.0/90)spikes.WriteLine(F(clock.Elapsed.TotalMilliseconds)+",SDL_GetJoysticks,"+F(dt)+",,");
                        if(ids==IntPtr.Zero)throw new Exception("SDL_GetJoysticks: "+Utf8(err()));
                        if(n<0||n>10000){free(ids);throw new Exception("Invalid joystick count "+n);}
                        HashSet<uint> seen=new HashSet<uint>();
                        try{
                            for(int i=0;i<n;i++){
                                uint id=unchecked((uint)Marshal.ReadInt32(ids,4*i));seen.Add(id);if(devs.ContainsKey(id))continue;
                                IntPtr joy=open(id);if(joy==IntPtr.Zero){changes.WriteLine(F(clock.Elapsed.TotalMilliseconds)+",OPEN_FAILED,"+id+","+Csv(Utf8(err()))+",,,,,,");continue;}
                                Dev d=new Dev();d.Ptr=joy;d.Guid=GuidText(guid,guidString,joy);d.Index=i;d.Name=Utf8(getName(joy));d.Vid=vid(joy);d.Pid=pid(joy);d.Axes=Math.Max(0,axes(joy));d.Buttons=Math.Max(0,buttons(joy));
                                if(d.Axes>1024||d.Buttons>4096){close(joy);throw new Exception("Invalid joystick capabilities");}
                                d.A=new short[d.Axes];d.B=new byte[d.Buttons];for(int j=0;j<d.Axes;j++)d.A[j]=axis(joy,j);for(int j=0;j<d.Buttons;j++)d.B[j]=button(joy,j);
                                devs.Add(id,d);LogDev(changes,clock,"OPEN",id,d);
                            }
                        }finally{free(ids);}
                        foreach(uint id in new List<uint>(devs.Keys))if(!seen.Contains(id)){Dev d=devs[id];LogDev(changes,clock,"REMOVED",id,d);close(d.Ptr);devs.Remove(id);}
                    }
                    long rStart=Stopwatch.GetTimestamp();
                    foreach(Dev d in devs.Values){for(int j=0;j<d.Axes;j++){short v=axis(d.Ptr,j);if(v!=d.A[j]){d.AxisChanges++;d.A[j]=v;}} for(int j=0;j<d.Buttons;j++){byte v=button(d.Ptr,j);if(v!=d.B[j]){d.ButtonChanges++;d.B[j]=v;}}}
                    double rd=Ms(Stopwatch.GetTimestamp()-rStart);readStat.Add(rd);
                    if(rd>=1000.0/90)spikes.WriteLine(F(clock.Elapsed.TotalMilliseconds)+",JoystickReads,"+F(rd)+",,");
                    if(clock.Elapsed.TotalSeconds>=nextFlush){nextFlush=clock.Elapsed.TotalSeconds+1;timeline.WriteLine(F(clock.Elapsed.TotalMilliseconds)+","+interval.N+","+F(interval.Max)+","+interval.Over11+","+F(intervalPump.Max)+","+devs.Count);interval=new Stat();intervalPump=new Stat();timeline.Flush();spikes.Flush();changes.Flush();}
                    Thread.Sleep(1);
                }
                foreach(uint id in devs.Keys)LogDev(changes,clock,"FINAL",id,devs[id]);
                timeline.WriteLine(F(clock.Elapsed.TotalMilliseconds)+","+interval.N+","+F(interval.Max)+","+interval.Over11+","+F(intervalPump.Max)+","+devs.Count);
            }
            using(StreamWriter w=new StreamWriter(Path.Combine(dir,"timings.csv"))){w.WriteLine("operation,calls,mean_ms,max_ms,ge_11_11ms,ge_40ms,ge_90ms,lt_0_1,0_1_to_0_5,0_5_to_1,1_to_2,2_to_5,5_to_11_11,11_11_to_40,ge_40");w.WriteLine(pollStat.Line("SDL_PollEvent"));w.WriteLine(pumpStat.Line("EventDrain"));w.WriteLine(listStat.Line("SDL_GetJoysticks"));w.WriteLine(readStat.Line("JoystickReads"));}
            using(StreamWriter w=new StreamWriter(Path.Combine(dir,"event_counts.csv"))){w.WriteLine("event_type,count");foreach(uint k in eventCounts.Keys)w.WriteLine("0x"+k.ToString("X")+","+eventCounts[k]);}
            File.AppendAllText(Path.Combine(dir,"runtime.txt"),"Elapsed seconds: "+F(clock.Elapsed.TotalSeconds)+"\r\nLoops: "+loops+"\r\nDrain cap hits: "+cap+"\r\n");
        } finally {
            if(close!=null)foreach(Dev d in devs.Values)close(d.Ptr);
            if(ev!=IntPtr.Zero)Marshal.FreeHGlobal(ev);
            if(win!=IntPtr.Zero && destroy!=null)destroy(win);
            if(initialized && quit!=null)quit();
            if(timer)timeEndPeriod(1);
            FreeLibrary(h);
            GC.KeepAlive(logger);
        }
    }
    static void LogDev(StreamWriter w,Stopwatch c,string action,uint id,Dev d){w.WriteLine(F(c.Elapsed.TotalMilliseconds)+","+action+","+id+","+Csv(d.Name)+",0x"+d.Vid.ToString("X4")+",0x"+d.Pid.ToString("X4")+","+d.Axes+","+d.Buttons+","+d.AxisChanges+","+d.ButtonChanges+","+d.Guid+","+d.Index);}
}
