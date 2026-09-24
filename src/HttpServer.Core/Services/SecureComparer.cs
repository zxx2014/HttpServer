using System.Security.Cryptography;
using System.Text;

namespace HttpServer.Core.Services;

/// <summary>恒时字符串比较,用于账号密码校验,防时序侧信道。</summary>
internal static class SecureComparer
{
    public static bool Equals(string? left, string? right)
    {
        var lb = Encoding.UTF8.GetBytes(left ?? "");
        var rb = Encoding.UTF8.GetBytes(right ?? "");
        return lb.Length == rb.Length
            && CryptographicOperations.FixedTimeEquals(lb, rb);
    }
}
