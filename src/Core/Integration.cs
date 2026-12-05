using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace TsEncodeFlow {
 public sealed class WorkerStatus {public bool Running,Paused;public int Pid,Active;public DateTime Updated;public string Message="";}
 public sealed class BatchProfile {
  public Preset Preset;public string OutputFolder,FileName;
  public string LivePresetKey="";
  public static string Key(Preset p)=>string.IsNullOrEmpty(p.FactoryId)?"custom:"+p.PresetId:"factory:"+p.FactoryId;
  public BatchProfile Resolve(Settings settings) {
   if(string.IsNullOrEmpty(LivePresetKey)){Validate();return Store.Clone(this);}
   var p=settings.Presets.SingleOrDefault(p=>Key(p)==LivePresetKey)??throw new InvalidDataException("BATが参照するプリセットが削除されています。自動化画面からBATを作成し直してください。");
   var resolved=new BatchProfile {Preset=Store.Clone(p),OutputFolder=settings.OutputFolder,FileName=string.IsNullOrWhiteSpace(p.FileName)?settings.FileName:p.FileName};resolved.Validate();return resolved;
  }
  public void Validate() {
   if(!string.IsNullOrEmpty(LivePresetKey)){if(!LivePresetKey.StartsWith("custom:",StringComparison.Ordinal)&&!LivePresetKey.StartsWith("factory:",StringComparison.Ordinal))throw new InvalidDataException("BATのプリセット参照が不正です。");return;}
   if(Preset==null)throw new InvalidDataException("BAT用プリセットが空です。自動化画面からBATを作成し直してください。");
   Commands.Validate(Preset);
   if(string.IsNullOrWhiteSpace(OutputFolder)||!Path.IsPathFullyQualified(OutputFolder)||string.IsNullOrWhiteSpace(FileName))throw new InvalidDataException("BAT用の保存先・ファイル名が不正です。BATを作成し直してください。");
   NameConditions.Validate(FileName);
  }
 }
 public static class Integration {
  public static string DataFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TS-Encode-Flow");
  public static string WorkerExe(string appFolder)=>Path.Combine(appFolder,"Worker","TS-Encode-Worker.exe");
  public static void Wake(string worker,string data) {
   if(!File.Exists(worker))throw new FileNotFoundException("変換ワーカーがありません。配布ZIP全体を展開してください。",worker);
   var info=new ProcessStartInfo(worker,"--data "+Processes.Quote(data)+" --serve"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(worker)};
   // Windows以外ではワーカーの標準出力を引き継がない。引き継ぐと起動したワーカーが
   // 呼び出し側（--enqueue CLI等）のパイプを保持し続け、呼び出し側が終わっても読み取り側がブロックする。
   // ワーカーの診断は worker-error.log とジョブログへ出るため、コンソール出力は破棄してよい。
   if(!OperatingSystem.IsWindows()){info.RedirectStandardOutput=true;info.RedirectStandardError=true;}
   var process=Process.Start(info);
   if(process!=null&&!OperatingSystem.IsWindows()){process.OutputDataReceived+=(_,_)=>{};process.ErrorDataReceived+=(_,_)=>{};process.BeginOutputReadLine();process.BeginErrorReadLine();}
  }
  public static void Send(string data,string action,string id=null) {
   Store.Save(Path.Combine(data,"Inbox",Guid.NewGuid().ToString("N")+".json"),new QueueManager.Request {Action=action,JobId=id});
  }
  public static string Bat(string worker,string data,string profile=null) {
   // EDCBX direct mode supplies FilePath as an environment variable instead of injecting it into script text.
   // Disable delayed expansion so Japanese names, ampersands, and ! remain literal inside the quoted argument.
   string Literal(string value){if(value.Contains('"')||value.Contains('\r')||value.Contains('\n'))throw new ArgumentException("BATのパスが不正です。");return value.Replace("%","%%");}
   string profileArg=profile==null?"":" --profile \""+Literal(Path.GetFullPath(profile))+"\"";
   return "@echo off\r\nsetlocal DisableDelayedExpansion\r\nchcp 65001 >nul\r\nrem _EDCBX_DIRECT_\r\nrem _EDCBX_HIDE_\r\nrem EDCBX: recording-completed hook (FilePath environment variable)\r\nif not defined FilePath exit /b 2\r\n\""+Literal(Path.GetFullPath(worker))+"\" --data \""+Literal(Path.GetFullPath(data))+"\""+profileArg+" --enqueue \"%FilePath%\"\r\nexit /b %errorlevel%\r\n";
  }
  public static void SaveBat(string file,string worker,string data)=>File.WriteAllText(file,Bat(worker,data),new UTF8Encoding(false));
  public static void SaveBat(string file,string worker,string data,Settings settings,Preset preset,bool followLatest=true) {
   if(followLatest&&!settings.Presets.Contains(preset))throw new ArgumentException("保存済みのプリセットを選択してください。");
   var snapshot=new BatchProfile {Preset=Store.Clone(preset),OutputFolder=settings.OutputFolder,FileName=string.IsNullOrWhiteSpace(preset.FileName)?settings.FileName:preset.FileName,LivePresetKey=followLatest?BatchProfile.Key(preset):""};snapshot.Validate();
   string profile=file+".profile.json";Store.Save(profile,snapshot);
   File.WriteAllText(file,Bat(worker,data,profile),new UTF8Encoding(false));
  }
  public static Settings LoadSettings(string data) {
   var settings=Store.Load(Path.Combine(data,"settings.json"),()=>new Settings());Store.Detect(settings);PresetCatalog.Upgrade(settings);return settings;
  }
  public static List<Job> ReadJobs(string data)=>Store.Load(Path.Combine(data,"queue.json"),()=>new List<Job>());
  public static WorkerStatus ReadStatus(string data)=>Store.Load(Path.Combine(data,"worker-status.json"),()=>new WorkerStatus());
 }
}
