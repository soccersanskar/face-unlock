// Stands in for FaceUnlock.exe in the test below: prints a line, waits, exits as told by stub.cfg.
// A third number in stub.cfg makes it ask for an early lift (twice), and send a signal the add-on does not know.
#include <windows.h>
#include <stdio.h>
int main(int argc,char**argv){ int code=1,ms=0,lift=0; FILE*f=fopen("stub.cfg","r"); if(f){ if(fscanf(f,"%d %d %d",&code,&ms,&lift)<2) return 99; fclose(f);} 
  FILE*r=fopen("stub.runs","a"); if(r){ fprintf(r,"%s\n",argc>2?argv[2]:""); fclose(r);}
  puts("Look at the camera"); if(lift) puts("\x01" "lift\n\x01" "lift\n\x01" "lifted"); fflush(stdout); Sleep(ms); FILE*d=fopen("stub.done","w"); if(d) fclose(d); puts("last line"); return code; }
