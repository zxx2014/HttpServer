#!/usr/bin/env bash
# 发布 Linux x64 自包含单文件
set -e
cd "$(dirname "$0")/.."
dotnet publish src/HttpServer -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -o publish/linux-x64
