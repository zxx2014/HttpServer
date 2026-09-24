#!/usr/bin/env bash
# 发布 macOS ARM64 (Apple Silicon) 自包含单文件
set -e
cd "$(dirname "$0")/.."
dotnet publish src/HttpServer -c Release -r osx-arm64 --self-contained true \
  -p:PublishSingleFile=true -o publish/osx-arm64
