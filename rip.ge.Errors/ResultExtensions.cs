namespace rip.ge.Errors;

public static class ResultExtensions
{
    public static Result<TResult> Map<TSource, TResult>(
        this Result<TSource> result,
        Func<TSource, TResult> mapFunc)
    {
        return result.IsSuccess ? mapFunc(result.Value!) : result.Error!;
    }
    
    public static TResult Match<TSource, TResult>(
        this Result<TSource> result,
        Func<TSource, TResult> onSuccess,
        Func<Error, TResult> onError)
    {
        return result.IsSuccess ? onSuccess(result.Value!) : onError(result.Error!);
    }
}
