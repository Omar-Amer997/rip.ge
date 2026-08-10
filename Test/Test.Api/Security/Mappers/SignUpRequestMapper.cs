using Riok.Mapperly.Abstractions;

using DomainSignUpRequest = Test.Domain.Security.Models.SignUpRequest;
using ApiSignUpRequest = Test.Api.Security.Models.Requests.SignUpRequest;

namespace Test.Api.Security.Mappers;

[Mapper]
public static partial class SignUpRequestMapper
{
    public static partial DomainSignUpRequest MapToDomain(this ApiSignUpRequest request);
}
