// Stands in for Windows' wtsapi32.dll in the test below, so that the sessions on the PC can be chosen: wts.cfg.
#include <windows.h>
#include <wtsapi32.h>
#include <stdio.h>
static void cfg(int&mine,int&other){ mine=other=0; FILE*f=fopen("wts.cfg","r"); if(f){ if(fscanf(f,"%d %d",&mine,&other)<2) other=0; fclose(f);} }
extern "C" {
BOOL WINAPI WTSQueryUserToken(ULONG,PHANDLE t){ int m,o; cfg(m,o); return m&&OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY|TOKEN_DUPLICATE,t); }
BOOL WINAPI WTSEnumerateSessionsW(HANDLE,DWORD,DWORD,PWTS_SESSION_INFOW*l,DWORD*n){ static WTS_SESSION_INFOW s={99,nullptr,WTSDisconnected}; *l=&s; *n=1; return TRUE; }
BOOL WINAPI WTSQuerySessionInformationW(HANDLE,DWORD,WTS_INFO_CLASS,LPWSTR*v,DWORD*cb){ static wchar_t who[]=L"dana",none[]=L""; int m,o; cfg(m,o); *v=o?who:none; *cb=sizeof who; return TRUE; }
void WINAPI WTSFreeMemory(PVOID){}
}
