namespace Shortpad.Contracts.Hosting
{
    /// <summary>
    /// 版本握手请求 payload
    /// </summary>
    public sealed record HandshakeRequest(int ClientVersion);
}