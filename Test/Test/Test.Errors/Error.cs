using System.Net;

namespace Test.Errors;

public abstract record Error(string ErrorCode, string Message, string Details, HttpStatusCode StatusCode);
