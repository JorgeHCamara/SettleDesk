using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Lambda;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.SQS;
using Amazon.StepFunctions;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>Builds the AWS SDK clients for real AWS or for LocalStack, from one set of options.</summary>
internal static class AwsClientFactory
{
    public static IAmazonS3 CreateS3(AwsOptions options)
    {
        // LocalStack is reached by host name or IP, so the bucket goes in the path, not the host.
        var config = new AmazonS3Config { ForcePathStyle = options.ServiceUrl is not null };
        Apply(config, options);
        return new AmazonS3Client(config);
    }

    public static IAmazonSQS CreateSqs(AwsOptions options)
    {
        var config = new AmazonSQSConfig();
        Apply(config, options);
        return new AmazonSQSClient(config);
    }

    public static IAmazonDynamoDB CreateDynamoDb(AwsOptions options)
    {
        var config = new AmazonDynamoDBConfig();
        Apply(config, options);
        return new AmazonDynamoDBClient(config);
    }

    public static IAmazonLambda CreateLambda(AwsOptions options)
    {
        var config = new AmazonLambdaConfig();
        Apply(config, options);
        return new AmazonLambdaClient(config);
    }

    public static IAmazonStepFunctions CreateStepFunctions(AwsOptions options)
    {
        var config = new AmazonStepFunctionsConfig();
        Apply(config, options);
        return new AmazonStepFunctionsClient(config);
    }

    private static void Apply(ClientConfig config, AwsOptions options)
    {
        if (options.ServiceUrl is null)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }
        else
        {
            config.ServiceURL = options.ServiceUrl.ToString();
            config.AuthenticationRegion = options.Region;
        }
    }
}
