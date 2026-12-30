// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    internal void TestHome(string report) {
      var basePath=Path.Combine(Path.GetDirectoryName(report),"home-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(basePath);
      homePreferencePath=Path.Combine(basePath,"preferences.json");
      homeFirmwareState=Path.Combine(basePath,"firmware");
      prefs.Home=new HomeLayout();
      prefs.Favorites.Clear();
      prefs.FirmwareMidi="No MIDI input";
      prefs.ReduceMotion=true;
      apps=Core.Discover(prefs);
      var daw=apps.FirstOrDefault(x=>x.Installed&&x.Name=="FL Studio");
      if(daw==null)throw new InvalidOperationException("The registered FL Studio fixture is unavailable.");
      string key=FavoriteKey("app",daw.Name);
      ChangeHomeFavorite(key);
      if(!Favorite(key))throw new InvalidOperationException("DAW pin failed.");
      ChangeHomeFavorite(key);
      if(Favorite(key))throw new InvalidOperationException("DAW unpin failed.");
      ChangeHomeFavorite(key);
      string firmware=Firmware.Packages(false).First(x=>Path.GetFileName(x).StartsWith("felucca-",StringComparison.OrdinalIgnoreCase));
      string engine=FavoriteKey("firmware",firmware);
      ChangeHomeFavorite(engine);
      MoveFavorite(1,0);
      if(prefs.Favorites[0]!=engine)throw new InvalidOperationException("Favorites did not reorder.");
      HomePrefs.Sections.Remove("FM-1");HomePrefs.Sections.Insert(0,"FM-1");
      HomePrefs.Hidden.Add("Devices");SaveHome();
      var reloaded=Core.Load(homePreferencePath);
      if(reloaded.Home.Sections[0]!="FM-1"||!reloaded.Home.Hidden.Contains("Devices")||reloaded.Favorites[0]!=engine)
        throw new InvalidOperationException("Home layout was not persisted.");
      HomePrefs.Hidden.Remove("Devices");SaveHome();
      if(Core.Load(homePreferencePath).Home.Hidden.Contains("Devices"))throw new InvalidOperationException("Devices was not restored.");
      SaveHome();
      File.WriteAllText(homePreferencePath,"invalid-fixture");
      if(!Core.Load(homePreferencePath).Favorites.Contains(key))throw new InvalidOperationException("Previous preference recovery failed.");
      SaveHome();
      string fixture=Path.Combine(Path.GetDirectoryName(report),"SonusAppFixture.exe");
      if(!Core.IsExecutable(fixture))throw new FileNotFoundException("Noncommercial test shortcut is missing.");
      var shortcut=new HomeShortcut{Id="home-fixture",Name="Home shortcut acceptance",Target=fixture,Folder=Path.GetDirectoryName(fixture),Category="Test"};
      ApplyShortcut(shortcut,true);
      var shortcutKey=FavoriteKey("shortcut",shortcut.Id);
      for(int i=0;i<8;i++)prefs.Favorites.Add(FavoriteKey("section",sections[i]));
      Navigate("Home");Application.DoEvents();
      var favorites=body.Controls.OfType<HomeCarousel>().First();
      favorites.ScrollTiles(4);
      if(favorites.Position<=0)throw new InvalidOperationException("Carousel cannot reach off-screen tiles.");
      if(!favorites.VerifyDragDoesNotClick())throw new InvalidOperationException("Drag invoked the selected tile.");
      var tile=ResolveHomeTile(shortcutKey);
      tile.Launch();
      WaitForPortable(()=>IsApplicationRunning(fixture),6000,"Custom executable launch");
      using(var running=FindApp(fixture))if(running!=null&&running.MainWindowHandle!=IntPtr.Zero)running.CloseMainWindow();
      var installed=ResolveHomeTile(key);
      installed.Launch();
      WaitForPortable(()=>IsApplicationRunning(daw.Executable),25000,"DAW launch from favorites");
      var fm=ResolveHomeTile(engine);
      fm.Launch();
      WaitForPortable(()=>firmwareStrip!=null&&firmwareStrip.EngineReady,12000,"FM-1 launch from favorites");
      firmwareStrip.FocusEngine();
      PauseVirtual(2000);
      firmwareStrip.Trigger(Keys.F3,180);
      WaitForPortable(()=>firmwareStrip.Recording,7000,"FM-1 recording");
      PauseVirtual(350);
      firmwareStrip.Trigger(Keys.A,700);
      PauseVirtual(820);
      firmwareStrip.Trigger(Keys.D,550);
      PauseVirtual(1100);
      firmwareStrip.ReturnHome();
      WaitForPortable(()=>firmwareProcess==null,9000,"FM-1 return to Home");
      var audioEvidence=Directory.GetFiles(Path.Combine(homeFirmwareState,"Music","fm1-emu"),"*.wav")
        .Select(File.ReadAllBytes).Single();
      if(!audioEvidence.Skip(44).Any(value=>value!=0))throw new InvalidOperationException("FM-1 shortcut produced no recorded audio.");
      CapturePage(Path.GetDirectoryName(report),"Home-1280x800");
      File.WriteAllLines(report,new[]{
        "PASS FL Studio favorites add, remove, restore and real application launch",
        "PASS multi-item reordering and firmware launch from favorites",
        "PASS horizontal overflow and synthetic drag suppression",
        "PASS launch of a registered custom executable shortcut",
        "PASS preference save, reload, section order, hide, restore and previous revision recovery",
        "PASS firmware recording produced non-silent PCM and returned to SONUS Home",
        "Physical touch and controller operation need a separate acceptance run."
      });
    }
  }
}
