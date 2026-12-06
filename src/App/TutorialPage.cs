using TsEncodeFlow;

namespace EncodeFlow.App;
// First-launch guide (Windows GUI only): what the app can convert, the tool
// downloads it needs, and the basic flow. Reopenable from 設定 at any time.
sealed class TutorialPage:ContentPage {
 readonly EngineClient client;int step;
 readonly ContentView body=new();readonly Label indicator=Pixel.Text("",13,Pixel.Muted,true);
 readonly Button back,next;
 public TutorialPage(EngineClient client) {
  this.client=client;Title="はじめに";BackgroundColor=Pixel.Surface;
  back=Pixel.Button("戻る",()=>Show(step-1));
  next=Pixel.Button("次へ",async()=>{if(step<2)Show(step+1);else await Close();},true);
  var footer=new Grid {ColumnDefinitions=new ColumnDefinitionCollection {new(GridLength.Auto),new(GridLength.Star),new(GridLength.Auto),new(GridLength.Auto)},ColumnSpacing=12,Padding=new Thickness(28,12,28,20)};
  footer.Add(Pixel.Button("スキップ",async()=>await Close()),0,0);footer.Add(indicator,1,0);footer.Add(back,2,0);footer.Add(next,3,0);
  var root=new Grid {RowDefinitions=new RowDefinitionCollection {new(GridLength.Star),new(GridLength.Auto)}};
  root.Add(body,0,0);root.Add(footer,0,1);Content=root;Show(0);
 }
 async Task Close()=>await Navigation.PopModalAsync();
 void Show(int index) {
  step=Math.Clamp(index,0,2);indicator.Text=(step+1)+" / 3";back.IsEnabled=step>0;next.Text=step<2?"次へ":"完了";
  body.Content=Pixel.Scroll(step switch {0=>Welcome(),1=>Downloads(),_=>Flow()});
 }
 View Welcome()=>Pixel.Stack(
  Pixel.Text("TS Encode Flow へようこそ",28,null,true),
  Pixel.Text("録画したTSを、MP4・MKVの動画に変換します。元のTSはそのまま残ります。番組名や放送日時はTS内から読み取り、ファイル名に使えます。",15),
  Pixel.Card(Pixel.Stack(Pixel.Text("対応している変換方式",20,null,true),
   Pixel.Text("エンコーダー",15,Pixel.Blue,true),
   Pixel.Text("・CPU（FFmpeg）：H.264（libx264）／HEVC（libx265）／AV1（SVT-AV1）\n・NVEncC：NVIDIA GPUで高速変換\n・QSVEncC：Intel GPUで高速変換\n・VCEEncC：AMD GPUで高速変換",14),
   Pixel.Text("出力",15,Pixel.Blue,true),
   Pixel.Text("・コンテナ：MP4／MKV\n・字幕：ASS変換／ARIB字幕そのまま（MKV）／両方。MP4はmov_text\n・解像度・画質はプリセットで選択（カスタム保存も可能）",14),
   Pixel.Text("そのほか",15,Pixel.Blue,true),
   Pixel.Text("・CMカット／チャプター付け（自動解析）\n・透過ロゴ消し（局ロゴを自動生成）\n・録画フォルダーの監視と自動変換\n・同時変換は最大8本まで",14))));
 View Downloads()=>Pixel.Stack(
  Pixel.Text("必要なファイルのダウンロード",28,null,true),
  Pixel.Text("変換には外部ツールが必要です。公式配布元から取得して自動で設定します。あとから「設定」でも同じ操作ができます。",15),
  Pixel.Card(Pixel.Stack(Pixel.Text("どれが必要？",20,null,true),
   Pixel.Text("・FFmpeg / ffprobe：必須。すべての変換で使います\n・NVEncC / QSVEncC / VCEEncC：お使いのGPUに合うものだけ（CPU変換だけなら不要）\n・CM解析・ロゴ消し：CMカットやロゴ消しを使う場合\n・EDCB 番組情報DLL：任意。なくてもTS内から局・番組情報を取得できます",14))),
  Pixel.Card(new ToolSetupView(client,()=>{})));
 View Flow()=>Pixel.Stack(
  Pixel.Text("使い方の流れ",28,null,true),
  Pixel.Card(Pixel.Stack(
   Pixel.Text("1. TSを追加",18,null,true),Pixel.Text("ダッシュボードの「TSを選ぶ」から録画ファイルを追加します。フォルダー監視を設定すれば、録画終了後に自動で追加されます。",14),
   Pixel.Text("2. プリセットを選ぶ",18,null,true),Pixel.Text("用途とエンコーダーに合わせたプリセットが用意されています。画質や解像度は自分用に調整して保存できます。",14),
   Pixel.Text("3. 変換を待つ",18,null,true),Pixel.Text("変換は常駐ワーカーが順に処理します。GUIを閉じても変換は続きます。CM確認やロゴ確認が必要な場合は、キューに表示されます。",14),
   Pixel.Text("4. 完成",18,null,true),Pixel.Text("動画は保存先フォルダー（初期設定はビデオ内の TS-Encode-Flow）に出力されます。元のTSは削除されません。",14))),
  Pixel.Text("この案内は「設定」の「チュートリアルを表示」からいつでも開けます。",13,Pixel.Muted));
}
