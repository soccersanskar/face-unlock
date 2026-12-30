// Plays the part of the Windows sign-in screen and drives the add-on through its COM interface.
#ifndef UNICODE
#define UNICODE
#endif
#define WIN32_NO_STATUS
#include <windows.h>
#undef WIN32_NO_STATUS
#include <initguid.h>
#include <ntstatus.h>
#include <credentialprovider.h>
#include <propkey.h>
#include <shlwapi.h>
#include <dpapi.h>
#define SECURITY_WIN32
#include <security.h>
#include <ntsecapi.h>
#include <sddl.h>
#include <stdio.h>
#include <string>
#include <atomic>
static const CLSID ID={0x7b0c6a52,0x3f0e,0x4c0b,{0x9c,0x55,0x6e,0x2b,0x5d,0x0f,0x8a,0x41}};
static int bad=0,good=0;
static void check(bool ok,const char*what){ (ok?good:bad)++; printf("%s %s\n",ok?"ok  ":"FAIL",what); fflush(stdout); }
#define UNK(T,IID) IFACEMETHODIMP QueryInterface(REFIID i,void**o)override{ if(i==IID_IUnknown||i==IID){*o=(T*)this;return S_OK;} *o=nullptr;return E_NOINTERFACE;} \
  IFACEMETHODIMP_(ULONG) AddRef()override{return 2;} IFACEMETHODIMP_(ULONG) Release()override{return 1;}
struct User:ICredentialProviderUser{ std::wstring sid,name; UNK(ICredentialProviderUser,IID_ICredentialProviderUser)
  IFACEMETHODIMP GetSid(LPWSTR*s)override{return SHStrDupW(sid.c_str(),s);} IFACEMETHODIMP GetProviderID(GUID*)override{return E_NOTIMPL;}
  IFACEMETHODIMP GetStringValue(REFPROPERTYKEY,LPWSTR*s)override{return SHStrDupW(name.c_str(),s);} IFACEMETHODIMP GetValue(REFPROPERTYKEY,PROPVARIANT*)override{return E_NOTIMPL;} };
struct Users:ICredentialProviderUserArray{ User u[2]; DWORD count=2; UNK(ICredentialProviderUserArray,IID_ICredentialProviderUserArray)
  IFACEMETHODIMP SetProviderFilter(REFGUID)override{return S_OK;} IFACEMETHODIMP GetAccountOptions(CREDENTIAL_PROVIDER_ACCOUNT_OPTIONS*)override{return E_NOTIMPL;}
  IFACEMETHODIMP GetCount(DWORD*n)override{*n=count;return S_OK;} IFACEMETHODIMP GetAt(DWORD i,ICredentialProviderUser**o)override{*o=&u[i];return S_OK;} };
struct PE:ICredentialProviderEvents{ std::atomic<int> n{0}; UINT_PTR ctx=0; UNK(ICredentialProviderEvents,IID_ICredentialProviderEvents)
  IFACEMETHODIMP CredentialsChanged(UINT_PTR c)override{ctx=c;n++;return S_OK;} };
struct CE:ICredentialProviderCredentialEvents{ std::atomic<int> n{0}; std::atomic<bool> signal{false}; std::wstring last; UNK(ICredentialProviderCredentialEvents,IID_ICredentialProviderCredentialEvents)
  IFACEMETHODIMP SetFieldState(ICredentialProviderCredential*,DWORD,CREDENTIAL_PROVIDER_FIELD_STATE)override{return S_OK;}
  IFACEMETHODIMP SetFieldInteractiveState(ICredentialProviderCredential*,DWORD,CREDENTIAL_PROVIDER_FIELD_INTERACTIVE_STATE)override{return S_OK;}
  IFACEMETHODIMP SetFieldString(ICredentialProviderCredential*,DWORD,LPCWSTR s)override{if(wcschr(s,1)||wcsstr(s,L"lift"))signal=true;last=s;n++;return S_OK;}
  IFACEMETHODIMP SetFieldCheckbox(ICredentialProviderCredential*,DWORD,BOOL,LPCWSTR)override{return S_OK;} IFACEMETHODIMP SetFieldBitmap(ICredentialProviderCredential*,DWORD,HBITMAP)override{return S_OK;}
  IFACEMETHODIMP SetFieldComboBoxSelectedItem(ICredentialProviderCredential*,DWORD,DWORD)override{return S_OK;} IFACEMETHODIMP DeleteFieldComboBoxItem(ICredentialProviderCredential*,DWORD,DWORD)override{return S_OK;}
  IFACEMETHODIMP AppendFieldComboBoxItem(ICredentialProviderCredential*,DWORD,LPCWSTR)override{return S_OK;} IFACEMETHODIMP SetFieldSubmitButton(ICredentialProviderCredential*,DWORD,DWORD)override{return S_OK;}
  IFACEMETHODIMP OnCreatingWindow(HWND*)override{return S_OK;} };
static void cfg(int code,int ms,int lift=0){ DeleteFileA("stub.done"); DeleteFileA("data\\lock.log"); DeleteFileA("stub.runs"); FILE*f=fopen("stub.cfg","w"); fprintf(f,"%d %d %d",code,ms,lift); fclose(f); }
static int runs(){ int n=0; FILE*f=fopen("stub.runs","r"); if(f){ int c; while((c=fgetc(f))!=EOF) n+=c=='\n'; fclose(f);} return n; }
static int logged(const char*what){ int n=0; char l[400]; FILE*f=fopen("data\\lock.log","r"); if(f){ while(fgets(l,sizeof l,f)) if(strstr(l,what)) n++; fclose(f);} return n; }
// The account the latest scan looked for.
static std::string watched(){ std::string last; char l[200]; FILE*f=fopen("stub.runs","r"); if(f){ while(fgets(l,sizeof l,f)) last=std::string(l,strcspn(l,"\r\n")); fclose(f);} return last; }
static void lastUser(const wchar_t*sid){ RegSetKeyValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI",L"LastLoggedOnUserSID",REG_SZ,sid,DWORD((wcslen(sid)+1)*2)); }
// Read by the stand-in wtsapi32.dll: whether this screen's session has an owner, and whether somebody is signed in elsewhere.
static void sessions(int mine,int other){ FILE*f=fopen("wts.cfg","w"); fprintf(f,"%d %d",mine,other); fclose(f); }
// A person moving or clicking, as far as Windows can tell.
static void press(){ INPUT i[2]={}; i[0].type=i[1].type=INPUT_KEYBOARD; i[0].ki.wVk=i[1].ki.wVk=VK_SHIFT; i[1].ki.dwFlags=KEYEVENTF_KEYUP; SendInput(2,i,sizeof(INPUT)); }
static std::wstring me(){ HANDLE t; OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&t); BYTE b[256]; DWORD n; GetTokenInformation(t,TokenUser,b,sizeof b,&n); LPWSTR s; ConvertSidToStringSidW(((TOKEN_USER*)b)->User.Sid,&s); CloseHandle(t); return s; }
static void enrol(const std::wstring&sid){ fclose(_wfopen((L"data\\"+sid+L".face").c_str(),L"w")); std::wstring to=L"data\\"+sid+L".pw"; CopyFileW(L"data\\S-1-5-21-1.pw",to.c_str(),FALSE); }
static void savePw(){ const wchar_t p[]=L"P\u00e4ss w0rd"; DATA_BLOB in={sizeof p-2,(BYTE*)p},out; CryptProtectData(&in,nullptr,nullptr,nullptr,nullptr,CRYPTPROTECT_LOCAL_MACHINE,&out);
  FILE*f=_wfopen(L"data\\S-1-5-21-1.pw",L"wb"); fwrite(out.pbData,1,out.cbData,f); fclose(f); }
static bool exists(const char*p){return GetFileAttributesA(p)!=INVALID_FILE_ATTRIBUTES;}
static HRESULT(WINAPI*getClass)(REFCLSID,REFIID,void**); static HRESULT(WINAPI*canUnload)();
struct Screen{ IClassFactory*f=nullptr; ICredentialProvider*p=nullptr; ICredentialProviderCredential*c=nullptr; PE pe; CE ce; Users us; HRESULT use=E_FAIL; DWORD n=0;
  ICredentialProviderCredential*at(DWORD i){ ICredentialProviderCredential*x=nullptr; p->GetCredentialAt(i,&x); return x; }
  DWORD def(){DWORD d=0;BOOL a;p->GetCredentialCount(&n,&d,&a);return d;}
  Screen(CREDENTIAL_PROVIDER_USAGE_SCENARIO s=CPUS_LOGON,const wchar_t*second=L"S-1-5-21-2",DWORD accounts=2){ us.u[0].sid=L"S-1-5-21-1";us.u[0].name=L"PC\\dana";us.u[1].sid=second;us.u[1].name=L"PC\\other";us.count=accounts;
    getClass(ID,IID_IClassFactory,(void**)&f); if(FAILED(f->CreateInstance(nullptr,IID_ICredentialProvider,(void**)&p))) return;
    use=p->SetUsageScenario(s,0); if(FAILED(use)) return; ICredentialProviderSetUserArray*a; p->QueryInterface(IID_ICredentialProviderSetUserArray,(void**)&a); a->SetUserArray(&us); a->Release();
    p->Advise(&pe,77); DWORD d;BOOL al; p->GetCredentialCount(&n,&d,&al); if(n){p->GetCredentialAt(0,&c);c->Advise(&ce);} }
  bool autoNow(){DWORD d;BOOL a;p->GetCredentialCount(&n,&d,&a);return a&&d==0;}
  bool wait(int want,int ms){while(pe.n<want&&ms>0){Sleep(20);ms-=20;}return pe.n>=want;}
  CREDENTIAL_PROVIDER_GET_SERIALIZATION_RESPONSE ser(CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION&o){CREDENTIAL_PROVIDER_GET_SERIALIZATION_RESPONSE r;LPWSTR t;CREDENTIAL_PROVIDER_STATUS_ICON i;HRESULT h=c->GetSerialization(&r,&o,&t,&i);if(FAILED(h)){printf("GetSerialization %08lx\n",h);return CPGSR_NO_CREDENTIAL_FINISHED;}return r;}
  ~Screen(){ if(c){c->UnAdvise();c->Release();} if(p){p->UnAdvise();p->Release();} } };
static DWORD loads(){DWORD v=0,cb=4;RegGetValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\FaceUnlock",L"Loads",RRF_RT_REG_DWORD,nullptr,&v,&cb);return v;}
int main(){
  RegDeleteTreeW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\FaceUnlock"); CreateDirectoryA("data",nullptr); fclose(fopen("data\\S-1-5-21-1.face","w")); savePw(); sessions(0,0); lastUser(L"S-1-5-21-1");
  HMODULE m=LoadLibraryA("FaceUnlockProvider.dll"); check(m,"DLL loads"); if(!m) return 1;
  getClass=(decltype(getClass))(void*)GetProcAddress(m,"DllGetClassObject"); canUnload=(decltype(canUnload))(void*)GetProcAddress(m,"DllCanUnloadNow");
  { Screen s(CPUS_CREDUI); check(s.use==E_NOTIMPL,"stays out of admin prompts"); check(loads()==0,"admin prompts don't count toward the crash guard"); }
  { cfg(10,200); Screen s; check(s.n==1,"one tile, only for the enrolled account");
    DWORD fc; s.p->GetFieldDescriptorCount(&fc); bool f=fc==4; for(DWORD i=0;i<fc;i++){CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR*d;f=f&&SUCCEEDED(s.p->GetFieldDescriptorAt(i,&d));CoTaskMemFree(d->pszLabel);CoTaskMemFree(d);} check(f,"fields described");
    HBITMAP b=nullptr; check(SUCCEEDED(s.c->GetBitmapValue(0,&b))&&b,"icon loads"); DeleteObject(b);
    CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"no sign-in before a match");
    BOOL a; s.c->SetSelected(&a); check(!a,"picking the tile does not sign in by itself");
    check(s.wait(1,8000)&&s.pe.ctx==77,"match tells the sign-in screen"); check(s.ce.n>=1,"messages shown");
    check(s.autoNow(),"match offers automatic sign-in"); s.c->SetDeselected(); s.c->SetSelected(&a); check(a,"stays ready when the screen reselects it");
    auto r=s.ser(o); check(r==CPGSR_RETURN_CREDENTIAL_FINISHED,"credential returned");
    if(r==CPGSR_RETURN_CREDENTIAL_FINISHED){ auto*k=(KERB_INTERACTIVE_UNLOCK_LOGON*)o.rgbSerialization; auto str=[&](UNICODE_STRING&u){return std::wstring((wchar_t*)(o.rgbSerialization+(size_t)u.Buffer),u.Length/2);};
      check(str(k->Logon.LogonDomainName)==L"PC"&&str(k->Logon.UserName)==L"dana"&&str(k->Logon.Password)==L"P\u00e4ss w0rd","name and password packed correctly"); check(k->Logon.MessageType==KerbInteractiveLogon,"right sign-in type"); check(o.clsidCredentialProvider==ID,"tagged as ours"); CoTaskMemFree(o.rgbSerialization);}
    check(s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"a match works once only"); }
  { cfg(1,50); Screen s; BOOL a; s.c->SetSelected(&a); check(!s.wait(1,2500)&&!s.autoNow(),"no match, no sign-in"); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"no match, no credential");
    cfg(10,50); s.c->CommandLinkClicked(3); check(s.wait(1,8000),"Scan again works"); }
  { cfg(0,50); Screen s; BOOL a; s.c->SetSelected(&a); check(!s.wait(1,2500),"exit code 0 is not a match"); }
  { cfg(10,2500); Screen s; BOOL a; s.c->SetSelected(&a); Sleep(800); s.c->SetDeselected(); check(s.wait(1,6000)&&s.autoNow(),"choosing PIN doesn't stop it from recognising you"); }
  { cfg(10,300); Screen s; check(s.wait(1,8000)&&s.autoNow(),"starts by itself, without being picked"); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.ser(o)==CPGSR_RETURN_CREDENTIAL_FINISHED,"and signs in without a click"); CoTaskMemFree(o.rgbSerialization);
    int n=s.pe.n; Sleep(2200); check(s.pe.n==n,"once signed in, it stays quiet"); check(runs()==1,"one scan, however often the screen looks"); }
  { cfg(10,100); Screen s; s.wait(2,9000); Sleep(17000); check(runs()>=2,"watches again if a match went unused"); }
  { cfg(10,300); Screen s; check(s.wait(2,9000),"asks again if the clock picture held up the sign-in"); }
  { cfg(1,600,1); Screen s; BOOL a; s.c->SetSelected(&a); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; for(int i=0;i<250&&!logged("lifting the clock");i++) Sleep(20);
    check(logged("lifting the clock")==1&&s.pe.n==0&&!s.autoNow()&&s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"an early lift doesn't sign in by itself");
    check(!s.wait(1,2000)&&logged("scan ended with code 1")==1&&s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"nor when the scan then ends without a match");
    check(logged("lifting the clock")==1,"lifts once per scan"); check(s.ce.n>=1&&!s.ce.signal,"signals are never shown as messages"); check(logged("the program was started")==1,"the log says when the program started"); }
  { cfg(10,500,1); Screen s; CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.wait(1,8000)&&s.autoNow(),"lift, then match offers sign-in"); check(s.ser(o)==CPGSR_RETURN_CREDENTIAL_FINISHED,"lift, then match signs in"); CoTaskMemFree(o.rgbSerialization);
    check(s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"and only once"); int n=s.pe.n; Sleep(2000); check(s.pe.n==n&&runs()==1,"and then stays quiet"); check(logged("lifting the clock")==1,"no second tap when the match is used at once");
    check(logged("password handed to Windows, ")==1&&logged(" ms after the match")==1,"the log says how long the sign-in took"); }
  { cfg(10,500,1); Screen s; s.wait(2,9000); Sleep(100); check(logged("lifting the clock")==2,"taps again at the first retry if the lift came too soon"); }
  { cfg(10,200); Screen s; s.wait(1,8000); ULONGLONG t=GetTickCount64(); check(s.wait(4,3000)&&GetTickCount64()-t<1400,"without a lift, asks again quickly"); check(logged("lifting the clock")==1,"no space typed early on");
    CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.ser(o)==CPGSR_RETURN_CREDENTIAL_FINISHED,"a later retry signs in"); CoTaskMemFree(o.rgbSerialization); int n=s.pe.n; Sleep(1500); check(s.pe.n==n&&logged("lifting the clock")==1,"asking stops once the match is used"); }
  { cfg(10,1500); { Screen s; BOOL a; s.c->SetSelected(&a); Sleep(500);} Sleep(1000); check(canUnload()==S_OK,"closing mid-scan cleans up"); }
  { cfg(10,50); Screen s; BOOL a; s.c->SetSelected(&a); s.wait(1,8000); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; s.ser(o); LPWSTR t; CREDENTIAL_PROVIDER_STATUS_ICON i; s.c->ReportResult(STATUS_LOGON_FAILURE,0,&t,&i);
    check(t&&!exists("data\\S-1-5-21-1.pw"),"rejected password is deleted, with a message"); s.c->SetSelected(&a); check(!a&&!s.wait(2,2000),"never retries a rejected password"); }
  { savePw(); Screen s; check(s.use==E_NOTIMPL,"stays off after a refused sign-in, even if the sign-in screen restarts"); DeleteFileA("data\\S-1-5-21-1.pw"); }
  RegDeleteTreeW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\FaceUnlock");
  { Screen s; check(s.n==0,"no tile without a saved password"); } savePw();
  check(loads()==0,"normal closing resets the crash guard");
  { DWORD v=5; RegSetKeyValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\FaceUnlock",L"Loads",REG_DWORD,&v,4); Screen s; check(s.use==E_NOTIMPL,"steps aside after repeated crashes"); }
  RegDeleteTreeW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\FaceUnlock"); savePw();
  printf("-- several Windows accounts\n");
  { lastUser(L"S-1-5-21-2"); cfg(10,100); Screen s; DWORD d=s.def(); check(!s.wait(1,2500)&&runs()==0,"the last user has no face unlock: nobody else's face is looked for"); check(d==CREDENTIAL_PROVIDER_NO_DEFAULT,"and nobody else's tile is opened"); }
  { lastUser(L"S-1-5-21-2"); cfg(10,100); Screen s(CPUS_LOGON,L"S-1-5-21-2",1); check(s.wait(1,8000),"with a single account on the screen it still starts by itself"); }
  { lastUser(L"S-1-5-21-1"); cfg(10,1500); Screen s; BOOL a; s.c->SetSelected(&a); Sleep(300); press(); s.c->SetDeselected(); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(!s.wait(1,3500)&&!s.autoNow()&&s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"clicking another account stops the first one's scan, so it isn't signed in"); }
  { cfg(10,1500); Screen s; BOOL a; s.c->SetSelected(&a); Sleep(2600); s.c->SetDeselected(); check(s.wait(1,6000),"a screen that only dims, with nobody touching it, keeps looking"); }
  enrol(L"S-1-5-21-2");
  { lastUser(L"S-1-5-21-1"); cfg(10,1500); Screen s; check(s.n==2,"two accounts, two tiles"); Sleep(200); check(watched()=="S-1-5-21-1","starts with the one that used the PC last");
    ICredentialProviderCredential*b=s.at(1); BOOL a; press(); s.c->SetDeselected(); b->SetSelected(&a); check(s.wait(1,8000),"picking the second account is recognised"); Sleep(100);
    check(watched()=="S-1-5-21-2","and it looks for that account only"); CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION o; check(s.def()==1,"the sign-in goes to the second account");
    check(s.ser(o)==CPGSR_NO_CREDENTIAL_NOT_FINISHED,"the first account's password is not handed over"); LPWSTR t; CREDENTIAL_PROVIDER_STATUS_ICON i; CREDENTIAL_PROVIDER_GET_SERIALIZATION_RESPONSE r; b->GetSerialization(&r,&o,&t,&i); check(r==CPGSR_RETURN_CREDENTIAL_FINISHED,"the second account's is");
    if(r==CPGSR_RETURN_CREDENTIAL_FINISHED){ auto*k=(KERB_INTERACTIVE_UNLOCK_LOGON*)o.rgbSerialization; check(std::wstring((wchar_t*)(o.rgbSerialization+(size_t)k->Logon.UserName.Buffer),k->Logon.UserName.Length/2)==L"other","with the second account's name"); CoTaskMemFree(o.rgbSerialization);} b->Release(); }
  { lastUser(L"S-1-5-21-1"); cfg(10,800); Screen s; Sleep(200); ICredentialProviderCredential*b=s.at(1); BOOL a; b->SetSelected(&a); check(s.wait(1,8000)&&watched()=="S-1-5-21-2"&&s.def()==1,"picking another account without any deselect also ends the first scan"); b->Release(); }
  { std::wstring owner=me(); enrol(owner); std::string n(owner.begin(),owner.end()); sessions(1,0); lastUser(L"S-1-5-21-1"); cfg(10,100); Screen s(CPUS_LOGON,owner.c_str()); check(s.wait(1,8000)&&watched()==n&&s.def()==1,"a locked screen looks for the person who locked it, not the last sign-in"); }
  { sessions(0,1); lastUser(L"S-1-5-21-1"); cfg(10,200); Screen s; BOOL a; check(s.def()==0,"Switch user: opens on the last account"); s.c->SetSelected(&a); check(!s.wait(1,2500)&&runs()==0,"Switch user: nobody is signed back in by just being there");
    s.c->SetDeselected(); s.c->SetSelected(&a); check(s.wait(1,8000),"Switch user: picking the account starts it"); }
  { sessions(0,1); cfg(10,100); Screen s; s.c->CommandLinkClicked(3); check(s.wait(1,8000),"Switch user: Scan again starts it"); }
  { sessions(0,0); }
  { rename("FaceUnlock.exe","x.exe"); Screen s; BOOL a; HRESULT h=s.c->SetSelected(&a); check(SUCCEEDED(h)&&!a&&s.ce.last.find(L"could not start")!=std::wstring::npos,"missing program gives a message, not a crash"); rename("x.exe","FaceUnlock.exe"); }
  printf("%d passed, %d failed\n",good,bad); return bad; }
