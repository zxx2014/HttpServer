# HttpFileServer

简易 HTTP 文件服务器 —— 基于 **.NET 10 + Avalonia 12** 的跨平台桌面应用。
用 Avalonia 界面管理配置,内嵌 Kestrel 提供 HTTP 文件服务,支持虚拟目录、全局/按目录认证、上传与文件管理。

## 功能

- **目录浏览与下载**:浏览器访问虚拟目录即显示文件列表;下载支持 **Range 断点续传**(大文件 / 视频拖动)
- **上传**:网页端多选上传,带进度显示
- **管理**:网页端删除、重命名文件/文件夹
- **认证**:全局账号密码(Basic Auth)+ 每个虚拟目录可单独配置(继承全局 / 匿名 / 自定义账号)
- **虚拟目录**:任意个 URL 路径 ↔ 物理目录映射,**增删即时生效,无需重启**(端口/监听地址修改需重启)
- **端口可配置**:`0` = 自动分配;可选择仅本机(localhost)或局域网(所有网卡)
- **多语言**:简体中文 / 繁體中文 / English,桌面 UI 与网页目录页同步切换
- **系统托盘**:关闭窗口最小化到托盘继续服务,托盘菜单可启停/显示/退出
- **跨平台**:Windows / Linux / macOS

## 构建与运行

```bash
# 需要 .NET 10 SDK
dotnet build
dotnet run --project src/HttpServer
```

## 跨平台发布

```bash
scripts/publish-win-x64.cmd      # Windows x64 自包含单文件
bash scripts/publish-linux-x64.sh  # Linux x64
bash scripts/publish-osx-arm64.sh  # macOS Apple Silicon
```

发布产物在 `publish/<rid>/`。

> 网页端(登录/目录浏览/落地页)为纯静态前端,位于 `wwwroot/`。单文件发布只把程序集打进 exe,**`wwwroot` 目录须与 `HttpServer.exe` 同层放置**,否则网页端无法加载(服务仍可启动,仅网页 404)。

## 使用说明

1. 启动后点击 **添加** 建一个虚拟目录:填 **虚拟路径**(如 `/docs`,留空则为根 `/`)与 **物理路径**(点"浏览…"选择)。
2. 点 **启动服务**,状态变为运行中,复制地址在浏览器打开(如 `http://localhost:8080/docs`)。
3. **设置** 中可配置端口、监听地址、语言、全局认证、上传上限以及允许的操作(上传/删除/重命名)。
4. 关闭主窗口会最小化到托盘,服务继续;托盘"退出"才真正结束进程。

### 网页端操作

- 目录页顶部有 **上传** 按钮,可多选文件,实时显示进度
- 每个文件/文件夹行有 **重命名 / 删除** 操作
- 隐藏点开头文件(如 `.git`)的开关在设置中(HideDotFiles)

### 认证说明

- 全局启用账号密码后,认证方式为"继承全局"的目录都需要登录(浏览器弹出 Basic Auth 框)
- 目录级可选:继承全局 / 匿名 / 自定义账号密码

## 安全说明

- 路径穿越防护:URL 与上传文件名中的 `..` 等会被剥离/拒绝,无法访问物理目录之外
- 保留路径:管理端点统一在 `/.httpfs-api/*`,真实名为 `.httpfs-api` 的文件/目录会被此前缀遮蔽,请避免使用
- 若选择"局域网"监听,Windows 首次会弹出防火墙授权

## 配置

配置存于程序目录下 `config.json`(首次保存时生成,便携式),字段:

```jsonc
{
  "port": 8080,                 // 0 = 自动分配
  "bind": "Localhost",          // Localhost | Lan
  "language": "zh-Hans",        // zh-Hans | zh-Hant | en
  "maxUploadBytes": 1073741824, // null 或省略 = 不限
  "hideDotFiles": true,
  "allowUpload": true,
  "allowDelete": true,
  "allowRename": true,
  "globalAuth": { "enabled": false, "username": "", "password": "", "realm": "HttpServer" },
  "virtualDirectories": [
    { "virtualPath": "/", "physicalPath": "/path/to/share", "authMode": "Inherit", "enabled": true }
  ]
}
```

## 平台注意事项

- **Linux 托盘**:依赖 `StatusNotifierItem` / AppIndicator;GNOME 需安装扩展(如 `AppIndicator and KDE StatusNotifierItem`),Debian/Ubuntu 可 `sudo apt install libappindicator3-1`
- 若托盘不可用,服务仍正常运行,只是没有托盘图标
- 配置文件放在程序目录:若程序装到 `C:\Program Files` 等不可写位置,请改用其他目录或使用便携版

## 技术栈

- [Avalonia 12](https://docs.avaloniaui.net)(UI,内置 TrayIcon / DataGrid)
- ASP.NET Core 内嵌 Kestrel(HTTP 服务)
- CommunityToolkit.Mvvm(MVVM)
- System.Text.Json(配置持久化)
