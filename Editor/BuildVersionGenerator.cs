// Assets/Editor/BuildVersionGenerator.cs
// 빌드할 때 버전을 "YYMMDD.HH.N" 형식으로 자동으로 정합니다. (메뉴를 누를 필요 없음)
//
// 버전 기록 파일: BuildVersionLog.txt
//   위치: Player.log와 같은 폴더 (Application.persistentDataPath)
//     Windows : C:\Users\<사용자>\AppData\LocalLow\<회사명>\<제품명>\BuildVersionLog.txt
//     macOS   : ~/Library/Application Support/<회사명>/<제품명>/BuildVersionLog.txt
//
// 규칙
//   - 같은 날짜, 같은 시간대의 빌드 → 마지막 번호 + 1   (261202.13.1 → 261202.13.2)
//   - 시간대가 바뀌면 → 1로 초기화                      (261202.13.5 → 261202.15.1)
//   - 날짜가 바뀌면 → 기록 파일 내용을 모두 지우고 새로 기록 (261203.09.1)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class BuildVersionGenerator : IPreprocessBuildWithReport
{
    private const string LogFileName = "BuildVersionLog.txt";

    // true: 한국 시간(KST) 기준 / false: 빌드하는 PC의 로컬 시간
    private const bool UseKst = true;

    public int callbackOrder => 0;

    private static string LogPath => Path.Combine(Application.persistentDataPath, LogFileName);

    // 빌드 직전에 Unity가 자동으로 호출
    public void OnPreprocessBuild(BuildReport report)
    {
        DateTime now = UseKst ? DateTime.UtcNow.AddHours(9) : DateTime.Now;
        string date = now.ToString("yyMMdd");
        string hour = now.ToString("HH");
        string prefix = $"{date}.{hour}.";

        List<string> lines = ReadLog();

        // 날짜가 바뀌었으면 이전 기록 전부 삭제
        string lastVersion = GetLastVersion(lines);
        if (lastVersion == null || !lastVersion.StartsWith(date + "."))
            lines.Clear();

        // 같은 날짜·시간대면 +1, 아니면 1
        int count = 1;
        lastVersion = GetLastVersion(lines);
        if (lastVersion != null && lastVersion.StartsWith(prefix) &&
            int.TryParse(lastVersion.Substring(prefix.Length), out int last))
        {
            count = last + 1;
        }

        string version = prefix + count;

        if (lines.Count == 0)
            lines.Add($"# Build Version Log - {now:yyyy-MM-dd}");
        lines.Add($"{version} | {now:yyyy-MM-dd HH:mm:ss} | {report.summary.platform}");

        Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
        File.WriteAllLines(LogPath, lines);

        // 앱 버전 적용
        PlayerSettings.bundleVersion = version;          // Application.version
        PlayerSettings.Android.bundleVersionCode += 1;   // 스토어용 정수 (항상 증가해야 함)
        PlayerSettings.iOS.buildNumber = version;
        AssetDatabase.SaveAssets();

        Debug.Log($"[BuildVersion] {version} 로 빌드합니다. 기록 파일: {LogPath}");
    }

    private static List<string> ReadLog()
    {
        return File.Exists(LogPath)
            ? new List<string>(File.ReadAllLines(LogPath))
            : new List<string>();
    }

    // 기록 파일에서 마지막 버전 값 (예: "261202.13.4")
    private static string GetLastVersion(List<string> lines)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            return line.Split('|')[0].Trim();
        }
        return null;
    }
}
#endif
