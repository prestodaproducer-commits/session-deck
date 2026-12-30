// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sonus {
  internal static class Midi {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct InputCaps {
      internal ushort Manufacturer, Product;
      internal uint Version;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
      internal uint Support;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OutputCaps {
      internal ushort Manufacturer, Product;
      internal uint Version;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
      internal ushort Technology, Voices, Notes, ChannelMask;
      internal uint Support;
    }
    [DllImport("winmm.dll")] static extern uint midiInGetNumDevs();
    [DllImport("winmm.dll")] static extern uint midiOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint midiInGetDevCaps(UIntPtr id, out InputCaps caps, uint size);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint midiOutGetDevCaps(UIntPtr id, out OutputCaps caps, uint size);
    internal static string[] Inputs() {
      return Enumerable.Range(0, (int)midiInGetNumDevs()).Select(id => {
        InputCaps caps;
        return midiInGetDevCaps((UIntPtr)(uint)id, out caps, (uint)Marshal.SizeOf(typeof(InputCaps))) == 0 ? caps.Name : null;
      }).Where(name => !String.IsNullOrWhiteSpace(name)).ToArray();
    }
    internal static string[] Outputs() {
      return Enumerable.Range(0, (int)midiOutGetNumDevs()).Select(id => {
        OutputCaps caps;
        return midiOutGetDevCaps((UIntPtr)(uint)id, out caps, (uint)Marshal.SizeOf(typeof(OutputCaps))) == 0 ? caps.Name : null;
      }).Where(name => !String.IsNullOrWhiteSpace(name)).ToArray();
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void InputEvent(IntPtr handle, uint message, UIntPtr instance, UIntPtr data, UIntPtr time);
    [DllImport("winmm.dll", EntryPoint="midiInOpen")] static extern uint OpenInput(out IntPtr handle,uint id,InputEvent callback,UIntPtr context,uint flags);
    [DllImport("winmm.dll", EntryPoint="midiOutOpen")] static extern uint OpenOutput(out IntPtr handle,uint id,IntPtr callback,UIntPtr context,uint flags);
    [DllImport("winmm.dll")] static extern uint midiInStart(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint midiInStop(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint midiInClose(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint midiOutShortMsg(IntPtr handle,uint data);
    [DllImport("winmm.dll")] static extern uint midiOutClose(IntPtr handle);

    static uint FindPort(string name, bool input) {
      var matches = Enumerable.Range(0,(int)(input?midiInGetNumDevs():midiOutGetNumDevs())).Where(id => {
        if(input) { InputCaps caps; return midiInGetDevCaps((UIntPtr)(uint)id,out caps,(uint)Marshal.SizeOf(typeof(InputCaps)))==0 && caps.Name==name; }
        OutputCaps output;
        return midiOutGetDevCaps((UIntPtr)(uint)id,out output,(uint)Marshal.SizeOf(typeof(OutputCaps)))==0 && output.Name==name;
      }).ToArray();
      if(matches.Length!=1) throw new InvalidOperationException("Select a currently connected MIDI port with a unique name.");
      return (uint)matches[0];
    }
    static void Check(uint result) {
      if(result!=0) throw new InvalidOperationException("Windows MIDI returned result "+result+". Refresh ports and close any host holding the device.");
    }
    static void Silence(IntPtr handle) {
      for(uint ch=0;ch<16;ch++) {
        midiOutShortMsg(handle,0x7BB0u|ch);
        midiOutShortMsg(handle,0x78B0u|ch);
      }
    }
    internal static void Panic(string output) {
      IntPtr handle;
      Check(OpenOutput(out handle,FindPort(output,false),IntPtr.Zero,UIntPtr.Zero,0));
      try { Silence(handle); } finally { midiOutClose(handle); }
    }

    internal static uint MapControl(uint message,int? source,int? destination) {
      if((message&0xF0u)!=0xB0||!source.HasValue||!destination.HasValue||
         source.Value<0||source.Value>119||destination.Value<0||destination.Value>119||
         (message>>8&127u)!=(uint)source.Value) return message;
      return (message&~0x7F00u)|((uint)destination.Value<<8);
    }
    internal sealed class Route : IDisposable {
      readonly InputEvent callback;
      readonly System.Collections.Generic.Queue<uint> pending = new System.Collections.Generic.Queue<uint>();
      readonly System.Collections.Generic.HashSet<uint> activeNotes = new System.Collections.Generic.HashSet<uint>();
      readonly int channel;
      readonly int? learned,target;
      internal int? LastControl {get;private set;}
      IntPtr input,output;
      internal long Received {get;private set;}
      internal long Sent {get;private set;}
      long lost;
      internal long Dropped {get{return System.Threading.Interlocked.Read(ref lost);}}
      internal bool Faulted {get{return Dropped!=0;}}
      readonly string inputName;
      readonly System.Diagnostics.Stopwatch watch=System.Diagnostics.Stopwatch.StartNew();
      private Route(){callback=OnMessage;}
      internal uint Last {get;private set;}
      internal bool Forwarding {get{return output!=IntPtr.Zero;}}
      internal Route(string from,string to,int ch,int? learned=null,int? target=null) {
        inputName=from;channel=ch;this.learned=learned;this.target=target;
        callback=OnMessage;
        if(!String.IsNullOrEmpty(to)&&String.Equals(from,to,StringComparison.OrdinalIgnoreCase))
          throw new InvalidOperationException("Choose distinct MIDI input and output ports.");
        try {
          if(!String.IsNullOrEmpty(to)) Check(OpenOutput(out output,FindPort(to,false),IntPtr.Zero,UIntPtr.Zero,0));
          Check(OpenInput(out input,FindPort(from,true),callback,UIntPtr.Zero,0x30000));
          Check(midiInStart(input));
        } catch { Dispose(); throw; }
      }
      void OnMessage(IntPtr handle,uint message,UIntPtr context,UIntPtr data,UIntPtr time) {
        if(message==0x3c2||message==0x3c5||message==0x3c6||message==0x3cc){
          lock(pending){pending.Clear();System.Threading.Interlocked.Increment(ref lost);}return;
        }
        if(message!=0x3c3) return;
        uint value=(uint)data.ToUInt64();
        lock(pending) {
          if(Faulted)return;
          if(pending.Count==512){pending.Clear();System.Threading.Interlocked.Increment(ref lost);return;}
          pending.Enqueue(value);
        }
      }
      internal void Drain(Action<uint> observe=null) {
        if(watch.ElapsedMilliseconds>=750&&inputName!=null){watch.Restart();if(Inputs().Count(n=>n==inputName)!=1)System.Threading.Interlocked.Increment(ref lost);}
        if(Faulted){Panic();throw new InvalidOperationException("MIDI input interrupted. Reconnect and select the device again.");}
        uint[] data;
        lock(pending) { data=pending.ToArray(); pending.Clear(); }
        foreach(uint word in data) {
          uint status=word&255u;
          if(status<0x80||status>=0xF0||(channel>0&&(status&15u)!=channel-1)) continue;
          Received++;Last=word;if(observe!=null)observe(word);
          if((status&0xF0u)==0xB0&&(word>>8&127u)<120) LastControl=(int)(word>>8&127u);
          if(output==IntPtr.Zero) continue;
          Check(midiOutShortMsg(output,MapControl(word,learned,target)));
          Sent++;
          uint note=word&0x7F00u|(status&15u);
          if((status&0xF0u)==0x90&&(word&0x7F0000u)!=0) activeNotes.Add(note);
          if((status&0xF0u)==0x80||((status&0xF0u)==0x90&&(word&0x7F0000u)==0)) activeNotes.Remove(note);
        }
      }
      internal void Panic() { if(output!=IntPtr.Zero) { Silence(output); activeNotes.Clear(); } }
      public void Dispose() {
        if(input!=IntPtr.Zero) { midiInStop(input);midiInClose(input);input=IntPtr.Zero; }
        if(output!=IntPtr.Zero) {
          foreach(uint note in activeNotes)midiOutShortMsg(output,0x80u|note);
          activeNotes.Clear();
          midiOutClose(output);output=IntPtr.Zero;
        }
        GC.KeepAlive(callback);
      }
    }

    internal static string Summary(string[] names) { return names.Length == 0 ? "No legacy MIDI ports detected" : String.Join(", ", names); }
  }
}
