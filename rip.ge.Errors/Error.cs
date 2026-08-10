using System.Net;

namespace rip.ge.Errors;

public abstract record Error(string ErrorCode, string Message, string Details, HttpStatusCode StatusCode);
