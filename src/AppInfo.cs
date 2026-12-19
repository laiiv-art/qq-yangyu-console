using System;

namespace Saber
{
    // 产品名称、版本号与公开地址的唯一来源。
    internal static class AppInfo
    {
        public const string ProductName = "QQ养鱼一体化控制台";
        public const string Version = "1.5.0";
        public const string AssemblyVersion = "1.5.0.0";
        public const string ExeName = "SnowLumaConsole.exe";
        public const string RepoOwner = "laiiv-art";
        public const string RepoName = "qq-yangyu-console";
        public const string RepoUrl = "https://github.com/" + RepoOwner + "/" + RepoName;
        public const string DefaultUpdateApi = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
        public const string DefaultReleasePage = RepoUrl + "/releases";
        public const string DefaultCatalogUrl = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/main/components.json";
        public const string FirstUseGuideUrl = RepoUrl + "/blob/main/docs/%E9%A6%96%E6%AC%A1%E4%BD%BF%E7%94%A8.md";
        public const string UserAgent = "SnowLumaConsole/" + Version;
        public const string DataDirName = "SnowLumaConsole";
        public const string MutexName = "Local\\SnowLumaConsole_7f2c1e36";
        public const string ActivateEventName = "Local\\SnowLumaConsole_Activate_7f2c1e36";
    }
}
