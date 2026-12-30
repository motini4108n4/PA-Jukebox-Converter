using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AdventureOST {
public static class Texts {
    public static readonly string[] Languages={"ja","en","ko","zh-CN","zh-TW"};
    static readonly Dictionary<string,string[]> Map=new Dictionary<string,string[]>();
    static void Add(string key,string row) { Map[key]=row.Split('|'); }
    static Texts() {
        Add("open","ファイルを開く|Open files|파일 열기|打开文件|開啟檔案");
        Add("folder","フォルダを開く|Open folder|폴더 열기|打开文件夹|開啟資料夾");
        Add("settings","設定|Settings|설정|设置|設定");
        Add("help","入力ガイド|Input guide|입력 안내|输入指南|輸入指南");
        Add("unpack","ファイルを展開|Unpack files|파일 압축 해제|解包文件|解包檔案");
        Add("parent","新しい展開フォルダの親を選択|Choose parent for a new unpacked folder|새 추출 폴더의 상위 폴더 선택|选择新解包文件夹的父文件夹|選擇新解包資料夾的上層資料夾");
        Add("guide","WAD はヘッダーのみ確認できます。復号には対応していません。正当に利用できるローカルの展開環境がある場合、ShowMiiWads の Extract → To Folder を使用し、展開済みの .app / U8 / AT7 を開いてください。AT7 は自動展開します。DSE の原音再生は未検証です。対応する自分の録音を曲別設定で指定できます。|WAD inspection reads headers only. Decryption is unsupported. With an authorized local extraction setup, use ShowMiiWads Extract → To Folder, then open the decrypted .app, U8 or AT7. AT7 is unpacked automatically. Native DSE playback is unverified. Assign a matching user recording in track settings if available.|WAD는 헤더만 확인하며 복호화는 지원하지 않습니다. 정당한 로컬 추출 환경에서 ShowMiiWads의 Extract → To Folder를 사용한 뒤 복호화된 .app, U8, AT7을 여세요. AT7은 자동으로 압축을 풉니다. DSE 재생은 미검증입니다. 개별 설정에서 대응 녹음을 지정할 수 있습니다.|WAD 仅检查标头，不支持解密。若有合法的本地提取环境，请使用 ShowMiiWads 的 Extract → To Folder，然后打开已解密的 .app、U8 或 AT7。AT7 会自动解包。DSE 原生播放尚未验证，可在曲目设置中指定对应的用户录音。|WAD 僅檢查標頭，尚不支援解密。若有合法的本機擷取環境，請使用 ShowMiiWads 的 Extract → To Folder，再開啟已解密的 .app、U8 或 AT7。AT7 會自動解包。DSE 原生播放尚未驗證，可在曲目設定中指定對應的使用者錄音。");
        Add("edit","曲の設定|Edit track|트랙 편집|编辑曲目|編輯曲目");
        Add("preview","試聴|Preview|미리 듣기|试听|試聽");
        Add("stop","停止|Stop|중지|停止|停止");
        Add("export","選択曲を変換|Convert checked|선택 항목 변환|转换所选|轉換所選");
        Add("all","全選択切替|Toggle all|전체 선택 전환|全选切换|切換全選");
        Add("id","内部 ID|Internal ID|내부 ID|内部 ID|內部 ID");
        Add("title","曲名|Title|곡명|曲名|曲名");
        Add("kind","形式|Type|형식|类型|類型");
        Add("status","照合状態|Match status|대조 상태|匹配状态|比對狀態");
        Add("category","分類|Category|분류|分类|分類");
        Add("ui","UI 言語|UI language|UI 언어|界面语言|介面語言");
        Add("titlelang","曲名言語|Title language|곡명 언어|曲名语言|曲名語言");
        Add("format","出力形式|Output format|출력 형식|输出格式|輸出格式");
        Add("ffmpeg","FFmpeg 実行ファイル|FFmpeg executable|FFmpeg 실행 파일|FFmpeg 程序|FFmpeg 執行檔");
        Add("vgm","vgmstream-cli（任意）|vgmstream-cli (optional)|vgmstream-cli (선택)|vgmstream-cli（可选）|vgmstream-cli（選填）");
        Add("tag","tag-cli（任意）|tag-cli (optional)|tag-cli (선택)|tag-cli（可选）|tag-cli（選填）");
        Add("output","出力先|Output folder|출력 폴더|输出文件夹|輸出資料夾");
        Add("temp","一時フォルダ（任意・ASCII 推奨）|Temporary folder (optional, ASCII recommended)|임시 폴더 (선택, ASCII 권장)|临时文件夹（可选，建议 ASCII）|暫存資料夾（選填，建議 ASCII）");
        Add("cover","カバー画像（任意）|Cover image (optional)|표지 이미지 (선택)|封面图片（可选）|封面圖片（選填）");
        Add("album","アルバム|Album|앨범|专辑|專輯");
        Add("artist","アーティスト|Artist|아티스트|艺术家|演出者");
        Add("genre","ジャンル|Genre|장르|流派|類型");
        Add("loops","ループ回数（全体）|Loop count (common)|반복 횟수 (공통)|循环次数（共通）|循環次數（共通）");
        Add("target","目標秒数（0 は無効）|Target seconds (0 off)|목표 초 (0 꺼짐)|目标秒数（0 关闭）|目標秒數（0 關閉）");
        Add("fade","末尾フェード秒|End fade seconds|끝 페이드 초|结尾淡出秒数|結尾淡出秒數");
        Add("workers","同時変換数|Parallel workers|동시 변환 수|并行数|平行數");
        Add("bitrate","MP3 ビットレート (kbps)|MP3 bitrate (kbps)|MP3 비트레이트 (kbps)|MP3 比特率 (kbps)|MP3 位元率 (kbps)");
        Add("flaclevel","FLAC 圧縮レベル (0–8)|FLAC compression (0–8)|FLAC 압축 (0–8)|FLAC 压缩级别 (0–8)|FLAC 壓縮等級 (0–8)");
        Add("versions","対象版|Versions|대상 버전|适用版本|適用版本");
        Add("evidence","根拠・備考|Evidence / notes|근거 / 메모|依据 / 备注|依據 / 備註");
        Add("recording","対応する自分の録音（任意）|User recording (optional)|사용자 녹음 (선택)|用户录音（可选）|使用者錄音（選填）");
        Add("start","開始フレーム（任意）|Loop start frame (optional)|반복 시작 프레임 (선택)|循环起始帧（可选）|循環起始影格（選填）");
        Add("end","終了フレーム・排他（任意）|Loop end frame, exclusive (optional)|반복 끝 프레임, 제외 (선택)|循环结束帧，不含（可选）|循環結束影格，不含（選填）");
        Add("override","曲別設定（空欄は共通）|Track overrides (blank uses common)|개별 설정 (빈칸은 공통)|曲目设置（空白使用共通）|曲目設定（空白使用共通）");
        Add("save","保存|Save|저장|保存|儲存");
        Add("cancel","キャンセル|Cancel|취소|取消|取消");
        Add("browse","参照|Browse|찾아보기|浏览|瀏覽");
        Add("details","解析・ログ|Analysis / log|분석 / 로그|分析 / 日志|分析 / 記錄");
        Add("unmatched","未照合|Unmatched|미대조|未匹配|未比對");
        Add("estimated","推定|Estimated|추정|推定|推定");
        Add("confirmed","確定|Confirmed|확정|已确认|已確認");
        Add("unknown","不明|Unknown|불명|未知|未知");
        Add("shared","共有 BGM|Shared BGM|공유 BGM|共用 BGM|共用 BGM");
        Add("version","版別 BGM|Version BGM|버전별 BGM|版本 BGM|版本 BGM");
        Add("ambient","環境音|Ambience|환경음|环境音|環境音");
        Add("derived","派生曲|Variation|파생곡|变奏曲|衍生曲");
        Add("sfx","効果音|Sound effect|효과음|音效|音效");
        Add("ready","準備完了|Ready|준비 완료|就绪|就緒");
        Add("notice","DSE の音声再生は未検証です。解析は可能です。変換には対応するユーザー録音を曲別設定で指定してください。|DSE playback is unverified. Inspect the data or assign a matching user recording in track settings to convert it.|DSE 재생은 미검증입니다. 분석하거나 트랙 설정에서 대응하는 사용자 녹음을 지정하세요.|DSE 播放尚未验证。可分析数据，或在曲目设置中指定对应的用户录音以转换。|DSE 播放尚未驗證。可分析資料，或在曲目設定中指定對應的使用者錄音以轉換。");
        Add("working","処理中|Working|처리 중|处理中|處理中");
        Add("error","エラー|Error|오류|错误|錯誤");
        Add("pick","変換する曲をチェックしてください。|Check tracks to convert.|변환할 트랙을 선택하세요.|请勾选要转换的曲目。|請勾選要轉換的曲目。");
        Add("titlebar","PMD 冒険団 OST Tool|PMD Adventure Squad OST Tool|PMD 모험단 OST 도구|PMD 冒险团 OST 工具|PMD 冒險團 OST 工具");
    }
    public static string Get(string key,string lang) {
        string[] a; if(!Map.TryGetValue(key,out a)) return key;
        int i=Array.IndexOf(Languages,lang); return a[i<0?0:i];
    }
}
public static class WinLanguage {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool GetUserPreferredUILanguages(uint flags,out uint count,IntPtr buffer,ref uint size);
    public static string Current() {
        try {
            uint n=0, size=0; GetUserPreferredUILanguages(8,out n,IntPtr.Zero,ref size);
            if(size>1 && size<4096) {
                IntPtr p=Marshal.AllocHGlobal((int)size*2);
                try {
                    if(GetUserPreferredUILanguages(8,out n,p,ref size)) {
                        string first=Marshal.PtrToStringUni(p); if(!String.IsNullOrEmpty(first)) return Settings.NormalizeLanguage(first);
                    }
                } finally { Marshal.FreeHGlobal(p); }
            }
        } catch(Exception) {}
        return Settings.NormalizeLanguage(System.Globalization.CultureInfo.CurrentUICulture.Name);
    }
}
}
