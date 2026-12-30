// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sonus {
  internal static class KitInterchange {
    internal static readonly string[] Destinations={"Generic WAV kit","Ableton Live Drum Rack","FL Studio FPC","Koala Sampler","Ableton Simpler","FL Studio DirectWave","Maschine","Reason NN-XT","SFZ player","FM-1 firmware"};
    static readonly string[] Instructions={
      "Load the WAV files in pad order. Use pad-mapping.csv for note, channel and velocity ranges.",
      "Create a Drum Rack and drag a WAV onto the pad for its MIDI note. Use an Instrument Rack with velocity zones when reconstructing layers. Import audition.mid onto the instrument track if included.",
      "Create FPC and set each pad MIDI note. Load the WAVs into the corresponding pad layers and assign their velocity ranges with Layer Properties.",
      "Use Import Audio to load a WAV into each pad. Choose one WAV per pad when using this workflow. Use the mapping sheet to choose a representative velocity layer and set incoming notes in the host.",
      "Load one WAV into Simpler on a MIDI track. Check the root note, trigger and loop settings.",
      "Load the WAVs as zones in DirectWave. Set key and velocity ranges from the CSV. Check the edition supports editing.",
      "Load one WAV into each Sound in an empty Group. Set mappings from the CSV and save the Group with its samples.",
      "Open NN-XT and load the samples in the remote editor. Set root notes, key zones and velocity ranges from the CSV.",
      "Enable SFZ export. Open the SFZ beside its WAV files. Test both ends of every velocity layer.",
      "Keep these WAVs on the PC. Check the specific firmware documentation for sample format and import support. No automatic firmware transfer or flash operation is performed."
    };
    internal static void Write(string folder,string destination,IEnumerable<string> rows) {
      int index=Array.IndexOf(Destinations,destination);
      if(index<0)throw new ArgumentException("Choose a supported WAV interchange workflow.");
      var encoding=new UTF8Encoding(false);
      var mapping=new List<string>{"Pad,Bank,BankPad,MidiNote,MidiChannel,VelocityLow,VelocityHigh,File,Playback,GainDb,Pan,PitchSemitones,Choke"};
      mapping.AddRange(rows);
      File.WriteAllLines(Path.Combine(folder,"pad-mapping.csv"),mapping,encoding);
      File.WriteAllLines(Path.Combine(folder,"IMPORT.md"),new[]{
        "# "+destination,"",Instructions[index],"",
        "Keep the WAVs and pad-mapping.csv together until your project can reopen them. Ranges are inclusive. The same WAV can cover more than one range.",
        "Preview the imported clip or MIDI pattern, then save and reopen in the destination. This export uses WAV and a mapping sheet. It does not create a native host preset."
      },encoding);
    }
  }
}
