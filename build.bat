@echo off
setlocal
cd /d "%~dp0"
echo [1/2] 构建内核...
dotnet build "内核" -c Release -o "内核\out" || goto :fail
echo [2/2] 构建界面...
copy /y "内核\out\键盘灯效控制.dll" "界面\kernel.bin" >nul || goto :fail
dotnet build "界面" -c Release -o "界面\out" || goto :fail
echo.
echo 构建完成：界面\out\键盘灯效控制-v1.0.2.5.exe
pause
exit /b 0
:fail
echo 构建失败，请查看上面的错误。
pause
exit /b 1
