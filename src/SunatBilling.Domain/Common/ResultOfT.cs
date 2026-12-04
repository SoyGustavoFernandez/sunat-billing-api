namespace SunatBilling.Domain.Common;

public class Result<TValue> : Result
{
    private readonly TValue? _content;

    protected internal Result(TValue? value, bool isSuccess, Error error)
        : base(isSuccess, error) => _content = value;

    // Only accessible on success
    public TValue Value => IsSuccess
        ? _content!
        : throw new InvalidOperationException("The value of a failure result can not be accessed.");

    public static implicit operator Result<TValue>(TValue value) => Success(value);
    public static implicit operator Result<TValue>(Error error) => Failure<TValue>(error);
}
