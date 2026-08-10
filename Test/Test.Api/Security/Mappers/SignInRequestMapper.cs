using Riok.Mapperly.Abstractions;

using DomainSignInRequest = Test.Domain.Security.Models.SignInRequest;
using ApiSignInRequest = Test.Api.Security.Models.Requests.SignInRequest;

namespace Test.Api.Security.Mappers;

[Mapper]
public static partial class SignInRequestMapper
{
    public static partial DomainSignInRequest MapToDomain(this ApiSignInRequest request);
}
