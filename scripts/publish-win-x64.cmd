@echo off
REM 发布 Windows x64 自包含单文件
dotnet publish src\HttpServer -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -o publish\win-x64
