using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Diagnostics;

static class Updates {
 public const string VersionText="1.1.0";
 public const string Repository="ForgesOfTheImperium/Space-Marine-1-SMOPPC-Reforged";
 public const string Releases="https://github.com/"+Repository+"/releases/latest";
 public static Version ParseVersion(string tag){Version version;if(!Version.TryParse((tag??"").TrimStart('v','V'),out version))throw new InvalidDataException("Release has an unsupported version tag.");return version;}
 public static bool Matches(byte[] bytes,string digest){if(digest==null || !digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase))return false;using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").Equals(digest.Substring(7),StringComparison.OrdinalIgnoreCase);}
 static WebClient Client(){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;var client=new WebClient();client.Headers[HttpRequestHeader.UserAgent]="SMOPPC-Reforged/"+VersionText;client.Headers[HttpRequestHeader.Accept]="application/vnd.github+json";return client;}
 public static async Task Check(Form owner){
  try{
   Dictionary<string,object> release;using(var client=Client())release=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(await client.DownloadStringTaskAsync("https://api.github.com/repos/"+Repository+"/releases/latest"));
   if((bool)release["draft"] || (bool)release["prerelease"])throw new InvalidDataException("No stable release is available.");
   string tag=(string)release["tag_name"];if(ParseVersion(tag)<=ParseVersion(VersionText)){MessageBox.Show(owner,"You are up to date ("+VersionText+").","SMOPPC Reforged Updates");return;}
   if(MessageBox.Show(owner,"Version "+tag+" is available. Download and install it here?\n\nYou will be asked before the tool restarts. Extracted game files stay unchanged.","SMOPPC Reforged Updates",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   var assets=(System.Collections.IEnumerable)release["assets"];var asset=assets.Cast<Dictionary<string,object>>().FirstOrDefault(a=>((string)a["name"]).StartsWith("Space-Marine-1-SMOPPC-Reforged-",StringComparison.Ordinal) && ((string)a["name"]).EndsWith("-win-x64.zip",StringComparison.Ordinal));
   if(asset==null || !asset.ContainsKey("digest") || asset["digest"]==null)throw new InvalidDataException("A checksummed Windows download is unavailable. Please use the Releases page.");
   string url=(string)asset["browser_download_url"];if(!url.StartsWith("https://github.com/"+Repository+"/releases/download/",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected release download URL.");
   string stage=Path.Combine(Path.GetTempPath(),"SMOPPC-Reforged-Update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
   byte[] bytes;using(var client=Client())bytes=await client.DownloadDataTaskAsync(url);
   if(!Matches(bytes,(string)asset["digest"]))throw new InvalidDataException("SHA-256 verification failed. No update was installed.");
   UpdateInstaller.Stage(bytes,stage);
   if(MessageBox.Show(owner,"Download verified. Install "+tag+" and restart now? Previous versions will not be retained.","Update ready",MessageBoxButtons.YesNo)!=DialogResult.Yes){Directory.Delete(stage,true);return;}
   string runner=Path.Combine(stage,"UpdateRunner.exe");File.Copy(Application.ExecutablePath,runner);File.Copy(Application.ExecutablePath+".config",runner+".config");
   string root=Path.GetDirectoryName(Application.ExecutablePath),exe=Path.GetFileName(Application.ExecutablePath);
   Process.Start(new ProcessStartInfo(runner,"--apply-update "+Process.GetCurrentProcess().Id+" "+UpdateInstaller.Quote(root)+" "+UpdateInstaller.Quote(exe)){UseShellExecute=false,CreateNoWindow=true});
   Application.Exit();
  }catch(Exception e){MessageBox.Show(owner,"Update check/download failed: "+e.Message+"\n\nUse the Releases button to check manually.","SMOPPC Reforged Updates");}
 }
 public static void OpenReleases(){Process.Start(new ProcessStartInfo(Releases){UseShellExecute=true});}
}

// List selection and extraction check state are independent. Only the checkbox
// hit target toggles state during mouse messages; Space remains accessible.
class ArchiveCheckList : CheckedListBox {
 bool suppressMouseCheck;
 protected override void WndProc(ref Message message){
  bool mouse=message.Msg==0x201 || message.Msg==0x202 || message.Msg==0x203;
  bool previous=suppressMouseCheck;
  if(mouse){int x=(short)((long)message.LParam&65535),y=(short)(((long)message.LParam>>16)&65535);int index=IndexFromPoint(x,y);float scale;using(var g=CreateGraphics())scale=g.DpiX/96f;suppressMouseCheck=index<0 || x>=GetItemRectangle(index).Left+(int)(20*scale);}
  try{base.WndProc(ref message);}finally{if(mouse)suppressMouseCheck=previous;}
 }
 protected override void OnItemCheck(ItemCheckEventArgs e){if(suppressMouseCheck)e.NewValue=e.CurrentValue;base.OnItemCheck(e);}
}


