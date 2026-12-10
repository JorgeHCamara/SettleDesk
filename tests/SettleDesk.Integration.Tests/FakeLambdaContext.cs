using Amazon.Lambda.Core;

namespace SettleDesk.Integration.Tests;

internal sealed class FakeLambdaContext(string functionName) : ILambdaContext
{
    public string AwsRequestId => "test-request";

    public IClientContext ClientContext => null!;

    public string FunctionName => functionName;

    public string FunctionVersion => "$LATEST";

    public ICognitoIdentity Identity => null!;

    public string InvokedFunctionArn => $"arn:aws:lambda:ca-central-1:000000000000:function:{functionName}";

    public ILambdaLogger Logger => null!;

    public string LogGroupName => $"/aws/lambda/{functionName}";

    public string LogStreamName => "test";

    public int MemoryLimitInMB => 512;

    public TimeSpan RemainingTime => TimeSpan.FromSeconds(30);
}
