using TsEncodeFlow;

namespace EncodeFlow.App;
sealed class SettingsView:ContentView {
 public SettingsView(EngineClient client,Action<string> notice,Func<Task<string>> checkUpdates) {
  var s=client.Settings;Entry output=Pixel.Entry(s.OutputFolder),macro=Pixel.Entry(s.FileName),cache=Pixel.Entry(s.EncodeCacheFolder);var preview=Pixel.Text("",14,Pixel.Blue,true);bool sampleEpisode=true;
  void Preview(){try{preview.Text="出力例（話数"+(sampleEpisode?"あり":"なし")+"）："+Names.Render(macro.Text??"",new Metadata {Title="お気に入りの番組 第12話",Channel="テスト放送",OriginalName="録画",Start=DateTime.Today.AddHours(21),Episode=sampleEpisode?"12":"",Width=1920,Height=1080},client.Selected);}catch(Exception e){preview.Text=e.Message;}}
  macro.TextChanged+=(a,b)=>Preview();Preview();
  var cachePath=Pixel.Text("",13,Pixel.Muted);
  void CachePreview(){try{bool saved=string.Equals(cache.Text?.Trim()??"",s.EncodeCacheFolder??"",StringComparison.OrdinalIgnoreCase);cachePath.Text=(saved?"保存済みの保存先：":"未保存の保存先：")+EncodeCache.Root(client.Data,cache.Text??"");}catch(Exception e){cachePath.Text=e.Message;}}
  void SaveCache(){client.SaveCacheFolder(cache.Text);cache.Text=s.EncodeCacheFolder;CachePreview();notice("キャッシュ先を保存しました。次に開始する処理から適用します。");}
  cache.TextChanged+=(a,b)=>CachePreview();CachePreview();
  var cacheCard=Pixel.Card(Pixel.Stack(Pixel.Text("エンコード用キャッシュ",22,null,true),Pixel.Field("キャッシュの保存先（空欄＝標準）",cache),Pixel.Row(Pixel.Button("キャッシュ先を選択",async()=>{string? path=await Pickers.Folder();if(path!=null){cache.Text=path;SaveCache();}}),Pixel.Button("標準に戻す",()=>{cache.Text="";SaveCache();}),Pixel.Button("キャッシュ設定を保存",SaveCache,true)),cachePath,Pixel.Text("フォルダー選択・標準に戻す操作はその場で保存します。手入力した場合は「キャッシュ設定を保存」を押してください。\n再開用の映像区間・GPU変換の一時ファイル・CM解析用の一時PCM音声を保存します。指定先には専用のTS-Encode-Flow-Cacheフォルダーを作成します。\n動画の保存・検証が成功したら、このジョブのキャッシュを自動削除します。失敗・中止時は再試行用に保持します。\n保存後に開始する処理から適用します。実行中の処理や既存ファイルを移動しません。CM解析結果・インデックス・字幕・比較画像・ツール・設定は従来の場所です。",13,Pixel.Muted)));
  var toolInputs=new Dictionary<string,Entry>();
  var tools=Pixel.Stack(Pixel.Text("変換ツール",22,null,true),Pixel.Text("FFmpegとffprobeはすべての方式で必要です。\n日本語番組名のTS解析には、EDCB x64のEpgDataCap3.dllを指定できます。",13,Pixel.Muted));
  foreach(var pair in new[]{("Ffmpeg","FFmpeg · 必須"),("Ffprobe","ffprobe · 必須"),("Nvenc","NVEncC · NVIDIA"),("Vceenc","VCEEncC · AMD"),("Qsvenc","QSVEncC · Intel"),("EpgDll","EpgDataCap3.dll · 番組情報"),("ChapterExe","chapter_exe.exe · CM解析の構成ツール"),("LogoFrame","logoframe.exe · ロゴ検出"),("DelogoPlugin","DelogoHD.dll · ロゴ消しプラグイン"),("CmLogo","対象放送局のロゴLGD · 空欄＝自動生成"),("JoinLogoScript","join_logo_scpスクリプト · 空欄＝JL_標準.txt")}) {
   string key=pair.Item1;var property=typeof(Settings).GetProperty(key)!;var entry=Pixel.Entry((string)property.GetValue(s)!);toolInputs[key]=entry;
   var grid=new Grid {ColumnDefinitions=new ColumnDefinitionCollection {new(GridLength.Star),new(GridLength.Auto)},ColumnSpacing=12};grid.Add(entry,0,0);grid.Add(Pixel.Button("選択",async()=>{var files=await Pickers.Files(key=="EpgDll"||key=="DelogoPlugin"?".dll":key=="CmLogo"?".lgd":key=="JoinLogoScript"?".txt":".exe");if(files.Count>0)entry.Text=files[0];}),1,0);tools.Children.Add(Pixel.Field(pair.Item2,grid));
  }
  var links=new FlexLayout {Wrap=Microsoft.Maui.Layouts.FlexWrap.Wrap};foreach(var pair in new[]{("FFmpeg公式","https://ffmpeg.org/download.html"),("NVEncC","https://github.com/rigaya/NVEnc/releases"),("VCEEncC","https://github.com/rigaya/VCEEnc/releases"),("QSVEncC","https://github.com/rigaya/QSVEnc/releases"),("join_logo_scp","https://github.com/nekopanda/join_logo_scp")}){string url=pair.Item2;var b=Pixel.Button(pair.Item1,()=>Pickers.Open(url));b.Margin=new Thickness(0,0,8,8);links.Children.Add(b);}tools.Children.Add(links);
  var save=Pixel.Button("設定を保存",()=> {
   foreach(var pair in toolInputs)typeof(Settings).GetProperty(pair.Key)!.SetValue(s,pair.Value.Text??"");s.EncodeCacheFolder=cache.Text?.Trim()??"";s.OutputFolder=output.Text??"";s.FileName=macro.Text??"";client.Save();notice("保存先・キャッシュ・ファイル名・ツールの設定を保存しました。");
  },true);
  var updateStatus=Pixel.Text("起動時と6時間ごとにGitHubの正式リリースを確認します。",13,Pixel.Muted);
  var updates=Pixel.Card(Pixel.Stack(Pixel.Text("アプリの更新",22,null,true),Pixel.Text("現在のバージョン："+(typeof(SettingsView).Assembly.GetName().Version?.ToString(3)??"不明"),14),updateStatus,Pixel.Button("更新を確認",async()=>{updateStatus.Text="更新情報を確認中です…";updateStatus.Text=await checkUpdates();}),Pixel.Button("GitHubのリリースを開く",()=>Pickers.Open(Updates.ReleasesUrl))));
  Content=Pixel.Scroll(Pixel.Stack(Pixel.Card(Pixel.Stack(Pixel.Text("保存先とファイル名",22,null,true),Pixel.Field("動画の保存先",output),Pixel.Button("保存先を選択",async()=>{string? path=await Pickers.Folder();if(path!=null)output.Text=path;}),Pixel.Field("ファイル名マクロ",macro,"{Title} {TitleWithoutEpisode} {Channel} {Start:yyyyMMdd_HHmm} {Episode} {OriginalName} {ServiceId} {EventId} {Codec} {Engine}\n条件分岐：{if:Episode}{Title}_第{Episode}話{else}{Title}{endif}\n比較：{if:Width>=1920}HD{else}SD{endif} / {if:Channel==局名}…{endif}"),preview,Pixel.Button("話数あり／なしのプレビューを切り替え",()=>{sampleEpisode=!sampleEpisode;Preview();}))),cacheCard,Pixel.Card(new ToolSetupView(client,()=>{foreach(var item in toolInputs)item.Value.Text=(string)typeof(Settings).GetProperty(item.Key)!.GetValue(s)!;})),Pixel.Card(tools),save,updates,Pixel.Card(Pixel.Stack(Pixel.Text("設定・ログ",20,null,true),Pixel.Text(client.Data,12,Pixel.Muted),Pixel.Button("設定フォルダーを開く",()=>Pickers.Open(client.Data)),Pixel.Button("チュートリアルを表示",async()=>await Application.Current!.Windows[0].Page!.Navigation.PushModalAsync(new NavigationPage(new TutorialPage(client))))))));
 }
}
