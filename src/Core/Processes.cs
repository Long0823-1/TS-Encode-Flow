using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TsEncodeFlow {
 public sealed class ProcessResult {public int ExitCode;public string Output,Error;}
 public static class Processes {
  // Structured probes can exceed the bounded interactive log buffer. Stream
  // their stdout directly to disk rather than returning a silently cut prefix.
  public static async Task<ProcessResult> RunToFile(string exe,IEnumerable<string> args,string outputFile,CancellationToken cancellation,Action<string> log=null,int timeoutSeconds=0) {
   if(!File.Exists(exe))throw new FileNotFoundException("ツールが見つかりません。",exe);
   using var output=new FileStream(outputFile,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
   using var p=new Process {StartInfo=new ProcessStartInfo(exe,string.Join(" ",System.Linq.Enumerable.Select(args,Quote))) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Path.GetDirectoryName(exe)}};
   ToolPath(p.StartInfo,exe);
   using var job=new ChildJob();using var timeout=new CancellationTokenSource();using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,timeout.Token);
   if(timeoutSeconds>0)timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
   var error=new StringBuilder();object sync=new object();
   p.ErrorDataReceived+=(s,e)=>{if(e.Data==null)return;lock(sync){if(error.Length<2*1024*1024)error.AppendLine(e.Data);log?.Invoke(e.Data);}};
   p.Start();job.Assign(p);p.BeginErrorReadLine();
   using var cancelled=linked.Token.Register(()=>{job.Kill();try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}});
   var ended=Task.Run(()=>p.WaitForExit());
   try{await p.StandardOutput.BaseStream.CopyToAsync(output,linked.Token);await ended;}
   catch{job.Kill();try{await ended;}catch{}cancellation.ThrowIfCancellationRequested();if(timeout.IsCancellationRequested)throw new TimeoutException(Path.GetFileName(exe)+"がタイムアウトしました。");throw;}
   cancellation.ThrowIfCancellationRequested();if(timeout.IsCancellationRequested)throw new TimeoutException(Path.GetFileName(exe)+"がタイムアウトしました。");
   await output.FlushAsync(cancellation);
   return new ProcessResult {ExitCode=p.ExitCode,Output="",Error=error.ToString()};
  }
  public static string Quote(string value) {
   if(value.IndexOf('\0')>=0)throw new ArgumentException("NULは使用できません。");
   var b=new StringBuilder("\"");int slash=0;
   foreach(char ch in value){if(ch=='\\'){slash++;continue;}b.Append('\\',ch=='"'?slash*2+1:slash);slash=0;b.Append(ch);}b.Append('\\',slash*2);return b.Append('"').ToString();
  }
  public static List<string> Split(string command) {
   var args=new List<string>();var b=new StringBuilder();bool quoted=false,started=false;
   for(int i=0;i<command.Length;i++) {
    char c=command[i];if(c=='\0'||c=='\r'||c=='\n')throw new ArgumentException("追加引数に改行は使えません。");
    if(c=='\\') {int n=0;while(i<command.Length&&command[i]=='\\'){n++;i++;}if(i<command.Length&&command[i]=='"'){b.Append('\\',n/2);if(n%2==1)b.Append('"');else quoted=!quoted;started=true;}else{b.Append('\\',n);i--;}continue;}
    if(c=='"'){quoted=!quoted;started=true;continue;}if(char.IsWhiteSpace(c)&&!quoted){if(started){args.Add(b.ToString());b.Clear();started=false;}}else{b.Append(c);started=true;}
   }
   if(quoted)throw new ArgumentException("追加引数の引用符が閉じていません。");if(started)args.Add(b.ToString());return args;
  }
  // Linuxでは同梱ツールが自フォルダーの共有ライブラリ（libavisynth.so等）をdlopenで探すため、実行ファイルのフォルダーを子プロセスのLD_LIBRARY_PATH先頭へ足す。Windowsでは何もしない。
  static void ToolPath(ProcessStartInfo info,string exe) {
   if(OperatingSystem.IsWindows())return;string dir=Path.GetDirectoryName(Path.GetFullPath(exe));if(string.IsNullOrEmpty(dir))return;
   string current=info.EnvironmentVariables.ContainsKey("LD_LIBRARY_PATH")?info.EnvironmentVariables["LD_LIBRARY_PATH"]:null;info.EnvironmentVariables["LD_LIBRARY_PATH"]=string.IsNullOrEmpty(current)?dir:dir+Path.PathSeparator+current;
  }
  public static async Task<ProcessResult> Run(string exe,IEnumerable<string> args,CancellationToken cancellation,Action<string> log=null,int timeoutSeconds=0,string workingDirectory=null) {
   if(!File.Exists(exe))throw new FileNotFoundException("ツールが見つかりません。設定タブでパスを指定してください。",exe);
   using(var p=new Process {StartInfo=new ProcessStartInfo(exe,string.Join(" ",System.Linq.Enumerable.Select(args,Quote))) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=workingDirectory??Path.GetDirectoryName(exe)}})
   using(var job=new ChildJob())using(var timeout=new CancellationTokenSource())using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,timeout.Token)) {
    if(timeoutSeconds>0)timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
    var output=new StringBuilder();var error=new StringBuilder();object sync=new object();
    p.OutputDataReceived+=(s,e)=>{if(e.Data==null)return;lock(sync){if(output.Length<8*1024*1024)output.AppendLine(e.Data);log?.Invoke(e.Data);}};
    p.ErrorDataReceived+=(s,e)=>{if(e.Data==null)return;lock(sync){if(error.Length<2*1024*1024)error.AppendLine(e.Data);log?.Invoke(e.Data);}};
    if(workingDirectory!=null)p.StartInfo.EnvironmentVariables["PATH"]=workingDirectory+Path.PathSeparator+(p.StartInfo.EnvironmentVariables["PATH"]??"");
    ToolPath(p.StartInfo,exe);
    p.Start();job.Assign(p);p.BeginOutputReadLine();p.BeginErrorReadLine();
    using(linked.Token.Register(()=>{job.Kill();try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}}))await Task.Run(()=>p.WaitForExit());
    cancellation.ThrowIfCancellationRequested();if(timeout.IsCancellationRequested)throw new TimeoutException(Path.GetFileName(exe)+"がタイムアウトしました。");
    return new ProcessResult {ExitCode=p.ExitCode,Output=output.ToString(),Error=error.ToString()};
   }
  }
  // 前段の標準出力を後段の標準入力へ流すパイプライン（LinuxのAvsPipe→ffmpeg等）。
  // 両プロセスの標準エラーはログへ流し、キャンセル時は両方を止める。
  // 後段が先に失敗した場合は前段を止め、後段の終了コードを結果として返す。
  public static async Task<ProcessResult> RunPipeline(string exe1,IEnumerable<string> args1,string exe2,IEnumerable<string> args2,CancellationToken cancellation,Action<string> log=null,int timeoutSeconds=0,string workingDirectory=null) {
   if(!File.Exists(exe1))throw new FileNotFoundException("ツールが見つかりません。",exe1);
   if(!File.Exists(exe2))throw new FileNotFoundException("ツールが見つかりません。",exe2);
   using var p1=new Process {StartInfo=new ProcessStartInfo(exe1,string.Join(" ",System.Linq.Enumerable.Select(args1,Quote))) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=workingDirectory??Path.GetDirectoryName(exe1)}};
   using var p2=new Process {StartInfo=new ProcessStartInfo(exe2,string.Join(" ",System.Linq.Enumerable.Select(args2,Quote))) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=workingDirectory??Path.GetDirectoryName(exe2)}};
   ToolPath(p1.StartInfo,exe1);ToolPath(p2.StartInfo,exe2);
   using var job=new ChildJob();using var timeout=new CancellationTokenSource();using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,timeout.Token);
   if(timeoutSeconds>0)timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
   var error=new StringBuilder();object sync=new object();
   void OnError(object sender,DataReceivedEventArgs e){if(e.Data==null)return;lock(sync){if(error.Length<2*1024*1024)error.AppendLine(e.Data);log?.Invoke(e.Data);}}
   p1.ErrorDataReceived+=OnError;p2.ErrorDataReceived+=OnError;
   p2.OutputDataReceived+=(sender,e)=>{if(e.Data==null)return;lock(sync)log?.Invoke(e.Data);};
   p1.Start();job.Assign(p1);p2.Start();job.Assign(p2);
   p1.BeginErrorReadLine();p2.BeginErrorReadLine();p2.BeginOutputReadLine();
   using var cancelled=linked.Token.Register(()=>{job.Kill();try{if(!p1.HasExited)p1.Kill();}catch(InvalidOperationException){}try{if(!p2.HasExited)p2.Kill();}catch(InvalidOperationException){}});
   var ended1=Task.Run(()=>p1.WaitForExit());var ended2=Task.Run(()=>p2.WaitForExit());
   try{
    await p1.StandardOutput.BaseStream.CopyToAsync(p2.StandardInput.BaseStream,linked.Token);
    p2.StandardInput.Close();
    await Task.WhenAll(ended1,ended2);
   }catch(IOException)when(!cancellation.IsCancellationRequested&&!timeout.IsCancellationRequested){
    // 後段が先に終了してパイプが切れた場合。後段の終了コードを結果にする。
    try{if(!p1.HasExited)p1.Kill();}catch(InvalidOperationException){}
    try{await Task.WhenAll(ended1,ended2);}catch{}
    return new ProcessResult {ExitCode=p2.ExitCode!=0?p2.ExitCode:1,Output="",Error=error.ToString()};
   }catch{
    job.Kill();try{await Task.WhenAll(ended1,ended2);}catch{}
    cancellation.ThrowIfCancellationRequested();
    if(timeout.IsCancellationRequested)throw new TimeoutException(Path.GetFileName(exe2)+"がタイムアウトしました。");
    throw;
   }
   cancellation.ThrowIfCancellationRequested();
   if(timeout.IsCancellationRequested)throw new TimeoutException(Path.GetFileName(exe2)+"がタイムアウトしました。");
   return new ProcessResult {ExitCode=p2.ExitCode!=0?p2.ExitCode:p1.ExitCode,Output="",Error=error.ToString()};
  }
 }
 // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE also stops encoder muxer children on cancellation/exit.
 sealed class ChildJob:IDisposable {
  IntPtr handle;
  [StructLayout(LayoutKind.Sequential)] struct Basic {public long ProcessTime,JobTime;public uint Flags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
  [StructLayout(LayoutKind.Sequential)] struct Io {public ulong A,B,C,D,E,F;}
  [StructLayout(LayoutKind.Sequential)] struct Limits {public Basic Basic;public Io Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attributes,string name);
  [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job,int info,ref Limits limits,uint size);
  [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job,uint code);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  public ChildJob(){if(!OperatingSystem.IsWindows())return;handle=CreateJobObject(IntPtr.Zero,null);var limits=new Limits();limits.Basic.Flags=0x2000;if(handle==IntPtr.Zero||!SetInformationJobObject(handle,9,ref limits,(uint)Marshal.SizeOf(typeof(Limits)))){Dispose();throw new IOException("子プロセス管理を初期化できません。");}}
  public void Assign(Process p){if(handle==IntPtr.Zero)return;if(!AssignProcessToJobObject(handle,p.Handle)){try{p.Kill();}catch{}throw new IOException("子プロセス管理に登録できません。");}}
  public void Kill(){if(handle!=IntPtr.Zero)TerminateJobObject(handle,1);}
  public void Dispose(){if(handle!=IntPtr.Zero){CloseHandle(handle);handle=IntPtr.Zero;}}
 }
}
