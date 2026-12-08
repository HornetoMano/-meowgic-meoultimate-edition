// Meowgic Meoultimate Edition - instalador Windows (1.1)
// Copia BepInEx + os 8 mods para a pasta do Meowgic (Steam). Executar como
// administrador nao e necessario: usa a pasta selecionada pelo usuario.
// Compilacao: x86_64-w64-mingw32-g++ -O2 -mwindows -o MeowgicMeoultimateEdition-Setup.exe MeowgicMeoultimateInstaller.cpp
// Recurso de payload: RCDATA "PAYLOAD" (zipstore: pasta temporaria com os arquivos)

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <commdlg.h>
#include <shellapi.h>
#include <shlobj.h>
#include <string>
#include <vector>
#include <algorithm>
#include <functional>

#ifndef IDC_STATIC
#define IDC_STATIC -1
#endif

static const wchar_t* APP_TITLE = L"Meowgic Meoultimate Edition 1.1 - Instalador";
// Recurso RCDATA numerico (101) - MAKEINTRESOURCEW evita conversao ANSI
static const wchar_t* PAYLOAD_ID = (const wchar_t*)(uintptr_t)101;

static HWND g_hBox, g_hBrowse, g_hPath, g_hInstall, g_hLog, g_hUninstall, g_hClose;
static std::wstring g_gameDir;

// ---------------------------------------------------------------- utilidades
static bool FileExistsW(const std::wstring& p){ return GetFileAttributesW(p.c_str()) != INVALID_FILE_ATTRIBUTES; }
static bool DirExistsW(const std::wstring& p){ DWORD a=GetFileAttributesW(p.c_str()); return a!=INVALID_FILE_ATTRIBUTES && (a&FILE_ATTRIBUTE_DIRECTORY); }

static std::wstring JoinPath(const std::wstring& a, const std::wstring& b){
    if(a.empty()) return b;
    wchar_t last=a.back();
    if(last==L'\\'||last==L'/') return a+b;
    return a+L"\\"+b;
}

static std::string WideToUtf8(const std::wstring& w){
    if(w.empty()) return "";
    int n=WideCharToMultiByte(CP_UTF8,0,w.c_str(),-1,nullptr,0,nullptr,nullptr);
    std::string s(n-1,'\0');
    WideCharToMultiByte(CP_UTF8,0,w.c_str(),-1,&s[0],n,nullptr,nullptr);
    return s;
}
static std::wstring Utf8ToWide(const std::string& s){
    if(s.empty()) return L"";
    int n=MultiByteToWideChar(CP_UTF8,0,s.c_str(),-1,nullptr,0);
    std::wstring w(n-1,L'\0');
    MultiByteToWideChar(CP_UTF8,0,s.c_str(),-1,&w[0],n);
    return w;
}

static void LogLine(const std::wstring& line){
    if(!g_hLog) return;
    int len=GetWindowTextLengthW(g_hLog);
    SendMessageW(g_hLog,EM_SETSEL,len,len);
    SendMessageW(g_hLog,EM_REPLACESEL,FALSE,(LPARAM)(line.c_str()));
    SendMessageW(g_hLog,EM_REPLACESEL,FALSE,(LPARAM)L"\r\n");
    SendMessageW(g_hLog,EM_SCROLLCARET,0,0);
}

static bool MakeDirs(const std::wstring& path){
    if(path.empty()) return false;
    if(DirExistsW(path)) return true;
    std::wstring parent=path;
    size_t pos=parent.find_last_of(L"\\/");
    while(pos!=std::wstring::npos && pos>0){
        std::wstring p=parent.substr(0,pos);
        if(DirExistsW(p)) break;
        if(!CreateDirectoryW(p.c_str(),nullptr)) return false;
        pos=p.find_last_of(L"\\/");
    }
    return CreateDirectoryW(path.c_str(),nullptr)!=FALSE || DirExistsW(path);
}

static bool CopyFileW2(const std::wstring& src, const std::wstring& dst){
    MakeDirs(dst.substr(0,dst.find_last_of(L"\\/")));
    return CopyFileW(src.c_str(),dst.c_str(),FALSE)!=FALSE;
}

static bool ExtractPayload(const std::wstring& destDir){
    HRSRC res=FindResourceW(nullptr,PAYLOAD_ID,MAKEINTRESOURCEW(10)); // RT_RCDATA=10
    if(!res){ LogLine(L"ERRO: payload nao encontrado no executavel."); return false; }
    HGLOBAL h=LoadResource(nullptr,res);
    if(!h) return false;
    DWORD sz=SizeofResource(nullptr,res);
    const void* data=LockResource(h);
    if(!data||sz<4) return false;

    // Formato do payload: sequencia de registros [uint16 pathLen][path UTF-8][uint32 dataLen][dados]
    const unsigned char* p=(const unsigned char*)data;
    const unsigned char* end=p+sz;
    int count=0;
    while(p+2<=end){
        unsigned short plen=p[0]|(p[1]<<8); p+=2;
        if(p+plen+4>end) break;
        std::string rel((const char*)p,plen); p+=plen;
        unsigned int dlen=p[0]|(p[1]<<8)|(p[2]<<16)|((unsigned int)p[3]<<24); p+=4;
        if(p+dlen>end) break;
        std::wstring wrel=Utf8ToWide(rel);
        std::wstring dst=JoinPath(destDir,wrel);
        MakeDirs(dst.substr(0,dst.find_last_of(L"\\/")));
        HANDLE hf=CreateFileW(dst.c_str(),GENERIC_WRITE,0,nullptr,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
        if(hf!=INVALID_HANDLE_VALUE){
            DWORD wr=0; WriteFile(hf,p,dlen,&wr,nullptr); CloseHandle(hf);
            count++;
        }
        p+=dlen;
    }
    LogLine(std::wstring(L"Payload extraido: ")+std::to_wstring(count)+L" arquivos.");
    return count>0;
}

static void DeleteTree(const std::wstring& path){
    if(path.empty()||!DirExistsW(path)) return;
    WIN32_FIND_DATAW fd;
    std::wstring pat=JoinPath(path,L"*");
    HANDLE h=FindFirstFileW(pat.c_str(),&fd);
    if(h==INVALID_HANDLE_VALUE) return;
    do{
        if(!wcscmp(fd.cFileName,L".")||!wcscmp(fd.cFileName,L"..")) continue;
        std::wstring full=JoinPath(path,fd.cFileName);
        if(fd.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY) DeleteTree(full);
        else { SetFileAttributesW(full.c_str(),FILE_ATTRIBUTE_NORMAL); DeleteFileW(full.c_str()); }
    }while(FindNextFileW(h,&fd));
    FindClose(h);
    RemoveDirectoryW(path.c_str());
}

static bool IsGameDir(const std::wstring& d){
    return FileExistsW(JoinPath(d,L"Meowgic.exe")) && DirExistsW(JoinPath(d,L"Meowgic_Data"));
}

static std::wstring FindSteamGame(){
    // tenta caminhos padrao da Steam (C:..Z:)
    const wchar_t* drives=L"CDEFGHIJKLMNOPQRSTUVWXYZ";
    const wchar_t* prefs[]={ L"Program Files (x86)\\Steam", L"Program Files\\Steam", L"Steam" };
    for(int di=0;drives[di];di++){
        std::wstring root; root.push_back(drives[di]); root+=L":\\";
        for(auto pr: prefs){
            std::wstring steam=JoinPath(root,pr);
            std::wstring lib=JoinPath(steam,L"steamapps\\libraryfolders.vdf");
            if(FileExistsW(lib)){
                // parse simples: linhas "path" "..."
                HANDLE hf=CreateFileW(lib.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
                if(hf!=INVALID_HANDLE_VALUE){
                    DWORD sz=GetFileSize(hf,nullptr);
                    std::string buf(sz,'\0'); DWORD rd=0; ReadFile(hf,&buf[0],sz,&rd,nullptr); CloseHandle(hf);
                    size_t pos=0;
                    while(true){
                        size_t q1=buf.find("\"path\"",pos); if(q1==std::string::npos) break;
                        size_t q2=buf.find('"',q1+6); if(q2==std::string::npos) break;
                        size_t q3=buf.find('"',q2+1); if(q3==std::string::npos) break;
                        std::string p=buf.substr(q2+1,q3-q2-1);
                        for(char& c:p) if(c=='\\') c='/';
                        std::wstring cand=JoinPath(Utf8ToWide(p),L"steamapps\\common\\Meowgic");
                        if(IsGameDir(cand)) return cand;
                        pos=q3+1;
                    }
                }
            }
            std::wstring def=JoinPath(steam,L"steamapps\\common\\Meowgic");
            if(IsGameDir(def)) return def;
        }
    }
    return L"";
}

static void SetPathText(const std::wstring& p){
    SetWindowTextW(g_hPath,p.c_str());
    g_gameDir=p;
}

static void BrowseFolder(HWND hwnd){
    BROWSEINFOW bi{}; bi.hwndOwner=hwnd; bi.lpszTitle=L"Selecione a pasta do Meowgic (onde esta Meowgic.exe):";
    bi.ulFlags=BIF_RETURNONLYFSDIRS|BIF_NEWDIALOGSTYLE;
    LPITEMIDLIST pidl=SHBrowseForFolderW(&bi);
    if(pidl){
        wchar_t buf[MAX_PATH]; SHGetPathFromIDListW(pidl,buf);
        // freed below via CoTaskMemFree in SHBrowseForFolder return
        SetPathText(buf);
        if(!IsGameDir(buf)) LogLine(L"Aviso: Meowgic.exe nao encontrado nessa pasta. Confira o caminho.");
    }
}

static void DoInstall(HWND hwnd){
    std::wstring dir=g_gameDir;
    if(dir.empty()){ LogLine(L"Selecione a pasta do jogo primeiro."); return; }
    if(!IsGameDir(dir)){ LogLine(L"ERRO: Meowgic.exe nao encontrado em: "+dir); return; }
    EnableWindow(g_hInstall,FALSE); EnableWindow(g_hUninstall,FALSE);
    LogLine(L"Instalando em: "+dir);
    wchar_t tmpDir[MAX_PATH];
    if(!GetTempPathW(MAX_PATH,tmpDir)){ LogLine(L"ERRO: nao consegui obter a pasta temporaria."); EnableWindow(g_hInstall,TRUE); EnableWindow(g_hUninstall,TRUE); return; }
    std::wstring stage=JoinPath(tmpDir,L"MeowgicMeoultimateStage");
    DeleteTree(stage);
    CreateDirectoryW(stage.c_str(),nullptr);
    if(!ExtractPayload(stage)){ LogLine(L"ERRO ao extrair o payload."); EnableWindow(g_hInstall,TRUE); EnableWindow(g_hUninstall,TRUE); return; }

    // payload contem: BepInExPack\ (winhttp.dll, doorstop, core) + plugins\*.dll
    int ok=0, fail=0;
    std::function<void(const std::wstring&,const std::wstring&)> copyTree;
    copyTree=[&](const std::wstring& srcRoot,const std::wstring& dstRoot){
        WIN32_FIND_DATAW fd; std::wstring pat=JoinPath(srcRoot,L"*");
        HANDLE h=FindFirstFileW(pat.c_str(),&fd);
        if(h==INVALID_HANDLE_VALUE) return;
        do{
            if(!wcscmp(fd.cFileName,L".")||!wcscmp(fd.cFileName,L"..")) continue;
            std::wstring s=JoinPath(srcRoot,fd.cFileName), d=JoinPath(dstRoot,fd.cFileName);
            if(fd.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY){ MakeDirs(d); copyTree(s,d); }
            else if(CopyFileW2(s,d)) ok++; else fail++;
        }while(FindNextFileW(h,&fd));
        FindClose(h);
    };

    std::wstring bepinexStage=JoinPath(stage,L"BepInExPack\\BepInEx");
    std::wstring bepinexDst=JoinPath(dir,L"BepInEx");
    if(DirExistsW(bepinexStage)) copyTree(bepinexStage,bepinexDst);
    std::wstring pluginsStage=JoinPath(stage,L"plugins");
    if(DirExistsW(pluginsStage)){
        MakeDirs(JoinPath(dir,L"BepInEx\\plugins"));
        copyTree(pluginsStage,JoinPath(dir,L"BepInEx\\plugins"));
    }
    // doorstop na raiz do jogo
    wchar_t* cand[]={L"doorstop_config.ini",L"winhttp.dll",L".doorstop_version"};
    for(auto c: cand){
        std::wstring s=JoinPath(stage,JoinPath(L"BepInExPack",c));
        if(FileExistsW(s)) CopyFileW2(s,JoinPath(dir,c));
    }
    DeleteTree(stage);
    LogLine(L"Instalacao concluida. Arquivos copiados: "+std::to_wstring(ok)+(fail?L" (falhas: "+std::to_wstring(fail)+L")":L""));
    LogLine(L"Feche e abra o Meowgic pela Steam. Confira BepInEx\\LogOutput.log.");
    EnableWindow(g_hInstall,TRUE); EnableWindow(g_hUninstall,TRUE);
    MessageBoxW(hwnd,L"Meowgic Meoultimate Edition instalado!\n\nFeche e abra o Meowgic pela Steam.",L"Pronto",MB_OK|MB_ICONINFORMATION);
}

static void DoUninstall(HWND){
    std::wstring dir=g_gameDir;
    if(dir.empty()||!IsGameDir(dir)){ LogLine(L"Selecione a pasta correta do jogo."); return; }
    const wchar_t* mods[]={L"MeowgicXboxJoystick.dll",L"MeowgicSoloMagias.dll",L"MeowgicBots.dll",L"MeowgicProcedural.dll",L"MeowgicTower.dll",L"MeowgicSpellForge.dll",L"MeowgicNemesis.dll",L"MeowgicPergaminhos.dll"};
    std::wstring plug=JoinPath(dir,L"BepInEx\\plugins");
    for(auto m: mods) DeleteFileW(JoinPath(plug,m).c_str());
    LogLine(L"Mods removidos de BepInEx\\plugins (BepInEx mantido). Para remover tudo, apague a pasta BepInEx manualmente.");
}

static void AddControl(HWND parent,int id,const wchar_t* cls,const wchar_t* text,int x,int y,int w,int h,DWORD style=0){
    HWND ch=CreateWindowExW(style?WS_EX_CLIENTEDGE:0,cls,text,WS_CHILD|WS_VISIBLE|(style?style:0),x,y,w,h,parent,(HMENU)(INT_PTR)id,nullptr,nullptr);
    (void)ch;
}

static LRESULT CALLBACK WndProc(HWND hwnd,UINT msg,WPARAM wp,LPARAM lp){
    switch(msg){
    case WM_CREATE:{
        CreateWindowExW(0,L"STATIC",L"Meowgic Meoultimate Edition 1.1",WS_CHILD|WS_VISIBLE,16,12,560,24,hwnd,(HMENU)IDC_STATIC,nullptr,nullptr);
        CreateWindowExW(0,L"STATIC",L"Pasta do jogo (onde esta Meowgic.exe):",WS_CHILD|WS_VISIBLE,16,44,400,18,hwnd,(HMENU)IDC_STATIC,nullptr,nullptr);
        g_hPath=CreateWindowExW(WS_EX_CLIENTEDGE,L"EDIT",L"",WS_CHILD|WS_VISIBLE|ES_AUTOHSCROLL,16,66,440,24,hwnd,(HMENU)1001,nullptr,nullptr);
        g_hBrowse=CreateWindowExW(0,L"BUTTON",L"Procurar...",WS_CHILD|WS_VISIBLE,464,64,110,28,hwnd,(HMENU)1002,nullptr,nullptr);
        g_hUninstall=CreateWindowExW(0,L"BUTTON",L"Desinstalar mods",WS_CHILD|WS_VISIBLE,16,100,140,30,hwnd,(HMENU)1004,nullptr,nullptr);
        g_hInstall=CreateWindowExW(0,L"BUTTON",L"Instalar / Atualizar",WS_CHILD|WS_VISIBLE|BS_DEFPUSHBUTTON,164,100,170,30,hwnd,(HMENU)1003,nullptr,nullptr);
        g_hClose=CreateWindowExW(0,L"BUTTON",L"Fechar",WS_CHILD|WS_VISIBLE,342,100,110,30,hwnd,(HMENU)1005,nullptr,nullptr);
        g_hLog=CreateWindowExW(WS_EX_CLIENTEDGE,L"EDIT",L"",WS_CHILD|WS_VISIBLE|ES_MULTILINE|ES_AUTOVSCROLL|ES_READONLY|WS_VSCROLL,16,142,558,220,hwnd,(HMENU)1006,nullptr,nullptr);
        LogLine(L"Selecione a pasta do Meowgic (detectada automaticamente se encontrada).");
        std::wstring found=FindSteamGame();
        if(!found.empty()){ SetPathText(found); LogLine(L"Pasta detectada: "+found); }
        return 0;
    }
    case WM_COMMAND:{
        int id=LOWORD(wp);
        if(id==1002) BrowseFolder(hwnd);
        else if(id==1003) DoInstall(hwnd);
        else if(id==1004) DoUninstall(hwnd);
        else if(id==1005) DestroyWindow(hwnd);
        else if(id==1001 && HIWORD(wp)==EN_CHANGE){
            wchar_t buf[MAX_PATH]; GetWindowTextW(g_hPath,buf,MAX_PATH); g_gameDir=buf;
        }
        return 0;
    }
    case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(hwnd,msg,wp,lp);
}

int WINAPI WinMain(HINSTANCE hInstance,HINSTANCE,PSTR,int){
    const wchar_t* CLASS=L"MeowgicMeoultimateInstallerWnd";
    WNDCLASSEXW wc{}; wc.cbSize=sizeof(wc); wc.lpfnWndProc=WndProc; wc.hInstance=hInstance;
    wc.hbrBackground=(HBRUSH)(COLOR_WINDOW+1); wc.lpszClassName=CLASS;
    wc.hCursor=LoadCursor(nullptr,IDC_ARROW);
    wc.hIcon=LoadIcon(nullptr,IDI_APPLICATION);
    if(!RegisterClassExW(&wc)) return 1;
    HWND hwnd=CreateWindowExW(0,CLASS,APP_TITLE,WS_OVERLAPPED|WS_CAPTION|WS_SYSMENU,300,200,610,410,nullptr,nullptr,hInstance,nullptr);
    if(!hwnd) return 1;
    ShowWindow(hwnd,SW_SHOW); UpdateWindow(hwnd);
    MSG m;
    while(GetMessageW(&m,nullptr,0,0)>0){ TranslateMessage(&m); DispatchMessageW(&m); }
    return (int)m.wParam;
}
