// AvsPipe: AviSynthスクリプトを評価し、映像をy4mで標準出力へ流す小さなホスト。
// ffmpegのavisynthデマルチプレクサが使えない環境（L-SMASHソースで即終了する等）でも
// Windows経路と同じスクリプトをそのまま実行できるようにするためのもの。
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "avisynth_c.h"

static int write_plane(FILE*out,const AVS_VideoFrame*frame,int plane){
 int pitch=avs_get_pitch_p(frame,plane);
 int row=avs_get_row_size_p(frame,plane);
 int height=avs_get_height_p(frame,plane);
 const BYTE*ptr=avs_get_read_ptr_p(frame,plane);
 for(int y=0;y<height;y++){
  if(fwrite(ptr+(size_t)y*pitch,1,row,out)!=(size_t)row)return -1;
 }
 return 0;
}

int main(int argc,char**argv){
 if(argc<2){fprintf(stderr,"usage: AvsPipe <script.avs> [maxframes]\n");return 2;}
 long maxframes=argc>2?atol(argv[2]):-1;
 AVS_ScriptEnvironment*env=avs_create_script_environment(AVISYNTH_INTERFACE_VERSION);
 if(!env){fprintf(stderr,"AvsPipe: スクリプト環境を作成できません\n");return 1;}
 AVS_Value res=avs_invoke(env,"Import",avs_new_value_string(argv[1]),NULL);
 if(avs_is_error(res)){fprintf(stderr,"AvsPipe: %s\n",avs_as_string(res));return 1;}
 if(!avs_is_clip(res)){fprintf(stderr,"AvsPipe: スクリプトがクリップを返しませんでした\n");return 1;}
 AVS_Clip*clip=avs_take_clip(res,env);
 const AVS_VideoInfo*vi=avs_get_video_info(clip);
 if(!avs_has_video(vi)){fprintf(stderr,"AvsPipe: 映像がありません\n");return 1;}
 const char*chroma=NULL;
 int planes=0;
 if(avs_is_yv12(vi)){chroma="420";planes=3;}
 else if(avs_is_yv16(vi)){chroma="422";planes=3;}
 else if(avs_is_yv24(vi)){chroma="444";planes=3;}
 else if(avs_is_y8(vi)){chroma="mono";planes=1;}
 else{fprintf(stderr,"AvsPipe: 未対応のピクセル形式です (pixel_type=%d)\n",vi->pixel_type);return 1;}
 // 標準出力はバイナリ（Windowsでは _setmode が必要だが本ツールはLinux専用）
 setvbuf(stdout,NULL,_IOFBF,1<<20);
 fprintf(stdout,"YUV4MPEG2 W%d H%d F%u:%u I%c A0:0 C%s\n",vi->width,vi->height,
  vi->fps_numerator,vi->fps_denominator,
  vi->image_type&AVS_IT_TFF?'t':vi->image_type&AVS_IT_BFF?'b':'p',chroma);
 long total=vi->num_frames;
 if(maxframes>=0&&maxframes<total)total=maxframes;
 for(long n=0;n<total;n++){
  AVS_VideoFrame*frame=avs_get_frame(clip,(int)n);
  if(!frame){fprintf(stderr,"AvsPipe: フレーム %ld を取得できません\n",n);return 1;}
  fputs("FRAME\n",stdout);
  int rc=0;
  for(int p=0;p<planes;p++){
   int plane=p==0?AVS_PLANAR_Y:(p==1?AVS_PLANAR_U:AVS_PLANAR_V);
   if(write_plane(stdout,frame,plane)!=0){rc=-1;break;}
  }
  avs_release_video_frame(frame);
  if(rc!=0){fprintf(stderr,"AvsPipe: 書き込みに失敗しました\n");return 1;}
 }
 fflush(stdout);
 avs_release_clip(clip);
 avs_delete_script_environment(env);
 return 0;
}
