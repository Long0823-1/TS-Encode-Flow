using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TsEncodeFlow {
 public enum Engine { CPU, NVEncC, VCEEncC, QSVEncC, Vaapi }
 public enum Codec { H264, HEVC, AV1 }
 public enum Container { mp4, mkv }
 public enum SubtitleMode { Convert, AribRaw, Both }
 public enum RateMode { Quality, VBR, CBR }
 public enum Deinterlace { None, Yadif, YadifBob, Bwdif, BwdifBob }
 public enum State { Waiting, Running, Completed, Failed, Cancelled, Interrupted, NeedsInput, NeedsCmReview, NeedsLogo, NeedsLogoReview }
 [TypeConverter(typeof(ExpandableObjectConverter))]
 public sealed class Preset {
  [Browsable(false)] public string PresetId {get;set;}=Guid.NewGuid().ToString("N");
  public string FileName {get;set;}="";
  [Browsable(false)] public string FactoryId {get;set;}="";
  [Browsable(false)] public string Category {get;set;}="カスタム";
  [Browsable(false)] public string Summary {get;set;}="自分好みの変換設定";
  [Browsable(false)] public string Notes {get;set;}="";
  [Category("1. 変換"),DisplayName("名前")] public string Name {get;set;}="CPU H.264";
  [Category("1. 変換"),DisplayName("エンコーダー")] public Engine Engine {get;set;}=Engine.CPU;
  [Category("1. 変換"),DisplayName("コーデック")] public Codec Codec {get;set;}=Codec.H264;
  [Category("1. 変換"),DisplayName("コンテナー")] public Container Container {get;set;}=Container.mp4;
  [Category("1. 変換"),DisplayName("レート制御")] public RateMode RateMode {get;set;}=RateMode.Quality;
  [Category("1. 変換"),DisplayName("品質値"),Description("CPU: CRF、NVEncC/VCEEncC: CQP、QSVEncC: ICQ。小さいほど高画質。")]
  public int Quality {get;set;}=23;
  [Category("1. 変換"),DisplayName("映像kbps")] public int Bitrate {get;set;}=5000;
  [Category("1. 変換"),DisplayName("速度プリセット"),Description("CPU: fast/medium/slow、NVEncC: P1～P7、VCEEncC: balanced/speed/quality、QSVEncC: balanced/best/faster等。空欄なら各エンコーダーの標準。")]
  public string Speed {get;set;}="";
  [Category("1. 変換"),DisplayName("CPUスレッド数"),Description("0=自動。並列処理時は少なめに設定。")]
  public int Threads {get;set;}=0;
  [Category("2. 解像度"),DisplayName("幅"),Description("0=自動。幅・高さが両方0なら維持。")]
  public int Width {get;set;}=0;
  [Category("2. 解像度"),DisplayName("高さ")] public int Height {get;set;}=0;
  [Category("2. 解像度"),DisplayName("縦横比を保持"),Description("指定枠に収めます。黒帯は追加しません。放送のピクセル縦横比も考慮します。")]
  public bool KeepAspect {get;set;}=true;
  [Category("2. 解像度"),DisplayName("拡大を許可")] public bool AllowUpscale {get;set;}=false;
  [Category("3. フィルタ"),DisplayName("インターレース解除")] public Deinterlace Deinterlace {get;set;}=Deinterlace.Yadif;
  [Category("3. フィルタ"),DisplayName("フレームレート"),Description("空欄=維持。例: 30000/1001、60000/1001、24。GPU変換では指定時にFFmpegの可逆一時ファイルで前処理します（空き容量が必要）。")]
  public string Fps {get;set;}="";
  public bool AutoInverseTelecine {get;set;}=false;
  public CadenceMode Cadence {get;set;}=CadenceMode.Preset;
  public bool PipeGpu {get;set;}=false;
  public bool ResumeChunks {get;set;}=false;
  public int ChunkSeconds {get;set;}=120;
  public bool AllAudio {get;set;}=false;
  public string AudioStreams {get;set;}="";
  public int BitDepth {get;set;}=8;
  public VideoMatrix ColorMatrix {get;set;}=VideoMatrix.Preserve;
  public VideoMatrix InputColorMatrix {get;set;}=VideoMatrix.Preserve;
  public VideoRange ColorRange {get;set;}=VideoRange.Preserve;
  public DitherMode Dither {get;set;}=DitherMode.ErrorDiffusion;
  public bool DiagnoseSignal {get;set;}=false;
  public bool RepairTimeline {get;set;}=false;
  [Category("3. フィルタ"),DisplayName("クロップ左")] public int CropLeft {get;set;}=0;
  [Category("3. フィルタ"),DisplayName("クロップ上")] public int CropTop {get;set;}=0;
  [Category("3. フィルタ"),DisplayName("クロップ右")] public int CropRight {get;set;}=0;
  [Category("3. フィルタ"),DisplayName("クロップ下")] public int CropBottom {get;set;}=0;
  [Category("3. フィルタ"),DisplayName("ノイズ除去"),Description("CPU: hqdn3d、GPU: VPP KNN。")]
  public bool Denoise {get;set;}=false;
  [Category("3. フィルタ"),DisplayName("シャープ化")] public bool Sharpen {get;set;}=false;
  [Category("3. フィルタ"),DisplayName("透過ロゴを消す"),Description("登録済み局ロゴ（LGD）を使い、AviSynth＋DelogoHDで透過ロゴを逆算で除去します。logoframeで検出した表示区間とフェードに追随します。中間映像（可逆）を先に作るため容量と時間が追加で必要です。")]
  public bool RemoveLogo {get;set;}=false;
  public bool KeepSubtitles {get;set;}=true;
  [Category("3. 字幕"),DisplayName("字幕の格納形式"),Description("Convert=従来どおりASS/SRT等へ変換して格納。AribRaw=MKV保存時のみ、ARIB字幕を変換せずMatroska規格の S_ARIBSUB として生のまま格納（DRCS外字もそのまま残り、DRCS確認も不要。再生にはARIB字幕対応プレイヤー（mpv等）が必要）。Both=変換字幕とARIB生字幕の両方を格納（MKVのみ）。MP4保存時は常に変換字幕になります。")]
  public SubtitleMode SubtitleMode {get;set;}=SubtitleMode.Convert;
  public CmMode CmMode {get;set;}=CmMode.Off;
  public CmSource CmSource {get;set;}=CmSource.Sidecar;
  public bool CmReview {get;set;}=true;
  public bool CmNoLogo {get;set;}=false;
  public bool CmFallbackWithoutLogo {get;set;}=false;
  public string CmTrimFps {get;set;}="";
  public bool IgnoreSubtitleErrors {get;set;}=false;
  public bool EmbedMetadata {get;set;}=true;
  [Category("4. 音声"),DisplayName("音声をコピー"),Description("false=AACに変換。最初の選択サービス内の音声1本を対象にします。")]
  public bool CopyAudio {get;set;}=false;
  [Category("4. 音声"),DisplayName("AAC kbps")] public int AudioBitrate {get;set;}=192;
  [Category("5. 詳細"),DisplayName("サービスID"),Description("0=最高解像度の映像があるサービスを選択。複数番組TSでは対象SIDを明示できます。")]
  public int ServiceId {get;set;}=0;
  [Category("5. 詳細"),DisplayName("追加引数"),Description("選択エンコーダーに渡す追加引数。シェルは使いません。入出力ファイルや上書き指定の変更は不可。")]
  public string ExtraArgs {get;set;}="";
  public override string ToString()=>Name;
 }
 public sealed class Settings {
  public string EncodeCacheFolder {get;set;}="";
  [Category("1. 自動処理"),DisplayName("監視を有効にする")] public bool WatchEnabled {get;set;}=false;
  [Category("1. 自動処理"),DisplayName("録画フォルダー")] public string WatchFolder {get;set;}="";
  [Category("1. 自動処理"),DisplayName("サブフォルダーも監視")] public bool Recursive {get;set;}=false;
  [Category("1. 自動処理"),DisplayName("更新が止まってから待つ秒数"),Description("録画中ファイルを避けるため、サイズと更新時刻の安定・書き込みロックを確認します。録画後バッチ連携を推奨。")]
  public int QuietSeconds {get;set;}=60;
  [Category("1. 自動処理"),DisplayName("同時変換数")] public int Parallel {get;set;}=1;
  [Category("2. 出力"),DisplayName("保存先")] public string OutputFolder {get;set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"TS-Encode-Flow");
  [Category("2. 出力"),DisplayName("ファイル名マクロ"),Description("例: {Start:yyyyMMdd_HHmm}_{Channel}_{Title}。相対サブフォルダーも可。拡張子は自動。")]
  public string FileName {get;set;}="{Start:yyyyMMdd_HHmm}_{Channel}_{Title}";
  [Category("3. ツール"),DisplayName("ffmpeg.exe")] public string Ffmpeg {get;set;}="";
  [Category("3. ツール"),DisplayName("ffprobe.exe")] public string Ffprobe {get;set;}="";
  [Category("3. ツール"),DisplayName("NVEncC64.exe")] public string Nvenc {get;set;}="";
  [Category("3. ツール"),DisplayName("VCEEncC64.exe")] public string Vceenc {get;set;}="";
  [Category("3. ツール"),DisplayName("QSVEncC64.exe")] public string Qsvenc {get;set;}="";
  [Category("3. ツール"),DisplayName("VA-APIデバイス"),Description("LinuxのVA-APIエンコードで使うDRMデバイス。空欄なら /dev/dri/renderD128。")] public string VaapiDevice {get;set;}="";
  [Category("3. ツール"),DisplayName("EDCB EpgDataCap3.dll"),Description("任意。TSのEIT/SDTを日本語にデコードするEDCB x64のDLL。未指定でも.program.txtを利用できます。")]
  public string EpgDll {get;set;}="";
  public string Comskip {get;set;}="";
  public string ComskipIni {get;set;}="";
  public string ChapterExe {get;set;}="";
  public string LogoFrame {get;set;}="";
  public string CmLogo {get;set;}="";
  public string DelogoPlugin {get;set;}="";
  public string JoinLogoScript {get;set;}="";
  [Browsable(false)] public string CaptionTool {get;set;}="";
  [Browsable(false)] public List<Preset> Presets {get;set;}=PresetCatalog.Create();
  [Browsable(false)] public int SelectedPreset {get;set;}=0;
  [Browsable(false)] public int BatPresetIndex {get;set;}=-1;
  public void Validate() {
   if(Parallel<1||Parallel>8)throw new ArgumentException("同時変換数は1～8です。");
   if(QuietSeconds<3||QuietSeconds>86400)throw new ArgumentException("安定待ちは3～86400秒です。");
   if(string.IsNullOrWhiteSpace(OutputFolder)||string.IsNullOrWhiteSpace(FileName))throw new ArgumentException("保存先とファイル名マクロを指定してください。");
   if(WatchEnabled&&string.Equals(Path.GetFullPath(WatchFolder).TrimEnd('\\'),Path.GetFullPath(OutputFolder).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))throw new ArgumentException("録画フォルダーと保存先は分けてください。");
   NameConditions.Validate(FileName);
   EncodeCache.ValidateFolder(EncodeCacheFolder);
   if(Presets==null||Presets.Count==0)throw new ArgumentException("プリセットが必要です。");
  }
 }
 public sealed class Metadata {
  public string Title="",Channel="",Description="",Episode="",Source="",OriginalName="";
  public DateTime Start;
  public int PcrPid=-1;
  public int ServiceId,EventId,NetworkId,TransportId,Width,Height,VideoIndex,AudioIndex=-1,SubtitleIndex=-1,SubtitlePid=-1,VideoPid=-1;
  public string SubtitleCodec="";
  public double SubtitleStart;
  public string SubtitleStatus="";
  public string SubtitleWarning="";
  public long SubtitlePackets;
  public bool InverseTelecine;
  public string ColorSpace="",ColorRange="",ColorPrimaries="",ColorTransfer="",PixelFormat="",FieldOrder="";
  public List<AudioTrack> AudioTracks=new();
  public double Sar=1,Duration,Fps,VideoStart,AudioStart,FormatStart;
 }
 public sealed class Job {
  public List<string> EncodeCacheFolders=new();
  public string CacheCleanupWarning="";
  [System.Text.Json.Serialization.JsonIgnore] public string WorkingInput="";
  [System.Text.Json.Serialization.JsonIgnore] public string DelogoInput="";
  [System.Text.Json.Serialization.JsonIgnore] public string MediaInput=>string.IsNullOrEmpty(WorkingInput)?Input:WorkingInput;
  public TimelineRepairReport TimelineRepair;
  public string Id=Guid.NewGuid().ToString("N"),Input,Output="",Fingerprint,Message="",LogFile="",Command="";
  public State State=State.Waiting;
  public double Progress;
  public DateTime Created=DateTime.Now;
  public Preset Preset;
  public string PresetSource="";
  public string OutputFolder,FileName;
  public Metadata Metadata;
  public CmPlan Commercials;
  public TelecineResult Telecine;
  public AdvancedRun Advanced;
  public SignalReport Signal;
  public string LogoCandidate="";
  public List<DrcsGlyph> Glyphs=new List<DrcsGlyph>();
 }
 public static class Store {
  static Store(){Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);}
  public static JsonCodec Json=>new JsonCodec();
  public static T Clone<T>(T value)=>Json.Deserialize<T>(Json.Serialize(value));
  static readonly object saveGate=new object();
  public static void Save(string file,object value) {
   lock(saveGate) {
    Directory.CreateDirectory(Path.GetDirectoryName(file));string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
    try {
     File.WriteAllText(temp,Json.Serialize(value),new UTF8Encoding(false));
     for(int attempt=0;;attempt++)try {
      ProbeSaveLock(file);
      if(File.Exists(file))File.Replace(temp,file,file+".bak");else File.Move(temp,file);
      break;
     }catch(IOException)when(attempt<6&&File.Exists(temp)){System.Threading.Thread.Sleep(20<<attempt);}
    }catch(IOException e){throw new IOException("データの保存に失敗しました："+file+"。ファイルまたはバックアップの使用中・アクセス権・空き容量を確認してください。",e);}
    finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }
  }
  // POSIXでは他のプロセスが開いているファイルもrenameできてしまうため、Windowsと同様に共有違反として検出する。
  static void ProbeSaveLock(string file) {
   if(OperatingSystem.IsWindows()||!File.Exists(file))return;
   using(var probe=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)){}
   string bak=file+".bak";if(File.Exists(bak))using(var probe=new FileStream(bak,FileMode.Open,FileAccess.Read,FileShare.None)){}
  }
  public static T Load<T>(string file,Func<T> factory) {
   if(!File.Exists(file))return factory();
   try {
    for(int attempt=0;;attempt++)try{using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(stream))return Json.Deserialize<T>(reader.ReadToEnd());}catch(IOException)when(attempt<4){System.Threading.Thread.Sleep(20);}
   }catch(Exception e){throw new InvalidDataException("設定の読み込みに失敗しました。ファイルを保持しています："+file,e);}
  }
  public static string FindTool(params string[] names) {
   foreach(string dir in new[]{Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Tools"),AppDomain.CurrentDomain.BaseDirectory}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)))
    foreach(string name in names)try{string path=Path.Combine(dir.Trim('"'),name);if(File.Exists(path))return Path.GetFullPath(path);}catch(ArgumentException){}
   return "";
  }
  public static void Detect(Settings s) {
   bool win=OperatingSystem.IsWindows();
   if(!File.Exists(s.Ffmpeg))s.Ffmpeg=win?FindTool("ffmpeg.exe"):FindTool("ffmpeg.exe","ffmpeg");if(!File.Exists(s.Ffprobe))s.Ffprobe=win?FindTool("ffprobe.exe"):FindTool("ffprobe.exe","ffprobe");
   if(!File.Exists(s.Nvenc))s.Nvenc=win?FindTool("NVEncC64.exe","NVEncC.exe"):FindTool("NVEncC64.exe","NVEncC.exe","NVEncC64","NVEncC");if(!File.Exists(s.Vceenc))s.Vceenc=win?FindTool("VCEEncC64.exe","VCEEncC.exe"):FindTool("VCEEncC64.exe","VCEEncC.exe","VCEEncC64","VCEEncC");if(!File.Exists(s.Qsvenc))s.Qsvenc=win?FindTool("QSVEncC64.exe","QSVEncC.exe"):FindTool("QSVEncC64.exe","QSVEncC.exe","QSVEncC64","QSVEncC");
   if(!File.Exists(s.EpgDll))s.EpgDll=FindTool("EpgDataCap3.dll");
   if(!File.Exists(s.CaptionTool))s.CaptionTool=win?FindTool("CaptionProbe.exe"):FindTool("CaptionProbe.exe","CaptionProbe");
   if(!File.Exists(s.DelogoPlugin))s.DelogoPlugin=win?FindTool("DelogoHD.dll"):FindTool("libDelogoHD.so","DelogoHD.dll");
   if(!OperatingSystem.IsWindows()){if(!File.Exists(s.ChapterExe))s.ChapterExe=FindTool("chapter_exe");if(!File.Exists(s.LogoFrame))s.LogoFrame=FindTool("logoframe");}
  }
  public static string Fingerprint(string file) {var f=new FileInfo(file);return f.FullName.ToUpperInvariant()+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;}
 }
 public static class Names {
  public static string Safe(string value) {
   var invalid=Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToArray();string text=new string((value??"").Select(c=>invalid.Contains(c)||char.IsControl(c)?'_':c).ToArray()).Trim().TrimEnd('.');
   if(text.Length>120)text=text.Substring(0,120).TrimEnd('.',' ');
   if(Regex.IsMatch(text,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase))text="_"+text;
   return text;
  }
  public static string Render(string template,Metadata m,Preset p) {
   string title=string.IsNullOrWhiteSpace(m.Title)?m.OriginalName:m.Title;
   string withoutEpisode=Regex.Replace(title??"",@"(?:[#＃]\s*([0-9０-９]+)|第\s*([0-9０-９]+)\s*話)",match=>{string n=(match.Groups[1].Success?match.Groups[1].Value:match.Groups[2].Value).Normalize(NormalizationForm.FormKC);return int.TryParse(n,out int a)&&int.TryParse(m.Episode,out int b)&&a==b?"":match.Value;}).Trim();
   var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"Title",string.IsNullOrWhiteSpace(m.Title)?m.OriginalName:m.Title},{"Channel",string.IsNullOrWhiteSpace(m.Channel)?"不明局":m.Channel},{"OriginalName",m.OriginalName},{"ServiceId",m.ServiceId.ToString()},{"EventId",m.EventId.ToString()},{"NetworkId",m.NetworkId.ToString()},{"TransportId",m.TransportId.ToString()},{"Episode",m.Episode},{"Width",m.Width.ToString()},{"Height",m.Height.ToString()},{"Codec",p.Codec.ToString()},{"Engine",p.Engine.ToString()}};
    values["TitleWithoutEpisode"]=withoutEpisode;
    var conditions=new Dictionary<string,string>(values,StringComparer.OrdinalIgnoreCase);conditions["Channel"]=m.Channel??"";conditions["Title"]=m.Title??"";conditions["Start"]=m.Start==default?"":m.Start.ToString("yyyyMMdd_HHmm",CultureInfo.InvariantCulture);
   template=NameConditions.Expand(template,conditions);
   string result=Regex.Replace(template,@"\{([^{}:]+)(?::([^{}]+))?\}",match=> {
    if(match.Groups[1].Value.Equals("Start",StringComparison.OrdinalIgnoreCase))return Safe(m.Start.ToString(match.Groups[2].Success?match.Groups[2].Value:"yyyyMMdd_HHmm",CultureInfo.InvariantCulture));
    string value;if(!values.TryGetValue(match.Groups[1].Value,out value))throw new ArgumentException("未知のマクロ："+match.Value);return Safe(value);
   });
   if(result.Contains("{")||result.Contains("}")||Path.IsPathRooted(result))throw new ArgumentException("ファイル名マクロが不正です。");
   var parts=result.Replace('\\','/').Split('/');if(parts.Any(x=>x==".."||x=="."||string.IsNullOrWhiteSpace(x)))throw new ArgumentException("出力先の相対パスが不正です。");
   return Path.Combine(parts.Select(Safe).ToArray())+"."+p.Container;
  }
 }
}
