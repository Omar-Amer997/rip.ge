namespace rip.ge.Errors;

public record Result<T>(T? Value, Error? Error)
{
    public bool IsSuccess => Error is null;

    public static implicit operator Result<T>(T value) => new(value, null);

    public static implicit operator Result<T>(Error error) => new(default, error);
}

public sealed record Result(Error? Error) : Result<Result.SuccessValue>(SuccessValueInstance, Error)
{
    public readonly struct SuccessValue;

    private static readonly SuccessValue SuccessValueInstance = new();

    public static readonly Result Success = new(null);

    public static implicit operator Result(Error error) => new(error);
}
