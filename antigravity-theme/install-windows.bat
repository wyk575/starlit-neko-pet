@echo off
chcp 65001 >nul
set "SRC=%~dp0starlit-neko"
set "DST=%USERPROFILE%\.gemini\config\plugins\starlit-neko"

if not exist "%SRC%\plugin.json" (
    echo [错误] 未找到同目录下的 starlit-neko 插件文件夹！请先完整解压压缩包后再运行。
    pause
    exit /b 1
)

if not exist "%USERPROFILE%\.gemini\config\plugins" mkdir "%USERPROFILE%\.gemini\config\plugins"
xcopy "%SRC%" "%DST%" /E /I /Y >nul

if errorlevel 1 (
    echo [错误] 复制插件失败，请检查权限或手动复制 starlit-neko 文件夹。
) else (
    echo.
    echo [成功] 「星夜猫耳」Antigravity 皮肤插件已安装到：
    echo   %DST%
    echo.
    echo 请打开 Antigravity，在 Plugins/Customizations 页面或
    echo Settings ^> Appearance ^> Preset 中找到「星夜猫耳」点击 Apply 即可生效！
    echo.
)
pause
