using System;

namespace EfficientDynamoDb.Configs
{
    public class RegionEndpoint
    {
        private const string ChinaEndpointFormat = "https://{0}.{1}.amazonaws.com.cn"; // 0 - Service Name, 1 - Region
        private const string RegularEndpointFormat = "https://{0}.{1}.amazonaws.com"; // 0 - Service Name, 1 - Region
        
        // internal const string ServiceName = "dynamodb";

        private readonly string? _requestUriOverride;

        public string Region { get; }

        public static RegionEndpoint Create(string region)
        {
            return new RegionEndpoint(region);
        }

        public static RegionEndpoint Create(string region, string requestUri)
        {
            return new RegionEndpoint(region, requestUri);
        }

        public static RegionEndpoint Create(RegionEndpoint region, string requestUri)
        {
            return new RegionEndpoint(region.Region, requestUri);
        }

        private RegionEndpoint(string region)
        {
            Region = region;
        }

        private RegionEndpoint(string region, string requestUriOverride) : this(region)
        {
            _requestUriOverride = requestUriOverride;
        }

        internal string BuildRequestUri(string serviceName)
        {
            if (!string.IsNullOrEmpty(_requestUriOverride))
                return _requestUriOverride;

            var format = Region.StartsWith("cn-", StringComparison.OrdinalIgnoreCase)
                ? ChinaEndpointFormat
                : RegularEndpointFormat;
            return string.Format(format, serviceName, Region);
        }

        /// <summary>
        /// The US East (N. Virginia) endpoint.
        /// </summary>
        public static RegionEndpoint USEast1 { get; } = new RegionEndpoint("us-east-1");
        
        /// <summary>
        /// The US East (Ohio) endpoint.
        /// </summary>
        public static RegionEndpoint USEast2 { get; } = new RegionEndpoint("us-east-2");
        
        /// <summary>
        /// The US West (N. California) endpoint.
        /// </summary>
        public static RegionEndpoint USWest1 { get; } = new RegionEndpoint("us-west-1");
        
        /// <summary>
        /// The US West (Oregon) endpoint.
        /// </summary>
        public static RegionEndpoint USWest2 { get; } = new RegionEndpoint("us-west-2");
        
        /// <summary>
        /// The Africa (Cape Town) endpoint.
        /// </summary>
        public static RegionEndpoint AFSouth1 { get; } = new RegionEndpoint("af-south-1");
        
        /// <summary>
        /// The Asia Pacific (Hong Kong) endpoint.
        /// </summary>
        public static RegionEndpoint APEast1 { get; } = new RegionEndpoint("ap-east-1");

        /// <summary>
        /// The Asia Pacific (Taipei) endpoint.
        /// </summary>
        public static RegionEndpoint APEast2 { get; } = new RegionEndpoint("ap-east-2");
        
        /// <summary>
        /// The Asia Pacific (Mumbai) endpoint.
        /// </summary>
        public static RegionEndpoint APSouth1 { get; } = new RegionEndpoint("ap-south-1");
        
        /// <summary>
        /// The Asia Pacific (Hyderabad) endpoint.
        /// </summary>
        public static RegionEndpoint APSouth2 { get; } = new RegionEndpoint("ap-south-2");
        
        /// <summary>
        /// The Asia Pacific (Tokyo) endpoint.
        /// </summary>
        public static RegionEndpoint APNorthEast1 { get; } = new RegionEndpoint("ap-northeast-1");
        
        /// <summary>
        /// The Asia Pacific (Seoul) endpoint.
        /// </summary>
        public static RegionEndpoint APNorthEast2 { get; } = new RegionEndpoint("ap-northeast-2");
        
        /// <summary>
        /// The Asia Pacific (Osaka-Local) endpoint.
        /// </summary>
        public static RegionEndpoint APNorthEast3 { get; } = new RegionEndpoint("ap-northeast-3");
        
        /// <summary>
        /// The Asia Pacific (Singapore) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast1 { get; } = new RegionEndpoint("ap-southeast-1");
        
        /// <summary>
        /// The Asia Pacific (Sydney) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast2 { get; } = new RegionEndpoint("ap-southeast-2");
        
        /// <summary>
        /// The Asia Pacific (Jakarta) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast3 { get; } = new RegionEndpoint("ap-southeast-3");
        
        /// <summary>
        /// The Asia Pacific (Melbourne) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast4 { get; } = new RegionEndpoint("ap-southeast-4");

        /// <summary>
        /// The Asia Pacific (Malaysia) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast5 { get; } = new RegionEndpoint("ap-southeast-5");

        /// <summary>
        /// The Asia Pacific (New Zealand) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast6 { get; } = new RegionEndpoint("ap-southeast-6");

        /// <summary>
        /// The Asia Pacific (Thailand) endpoint.
        /// </summary>
        public static RegionEndpoint APSouthEast7 { get; } = new RegionEndpoint("ap-southeast-7");

        /// <summary>
        /// The Canada (Central) endpoint.
        /// </summary>
        public static RegionEndpoint CACentral1 { get; } = new RegionEndpoint("ca-central-1");

        /// <summary>
        /// The Canada West (Calgary) endpoint.
        /// </summary>
        public static RegionEndpoint CAWest1 { get; } = new RegionEndpoint("ca-west-1");

        /// <summary>
        /// The China (Beijing) endpoint.
        /// </summary>
        public static RegionEndpoint CNNorth1 { get; } = new RegionEndpoint("cn-north-1");
        
        /// <summary>
        /// The China (Ningxia) endpoint.
        /// </summary>
        public static RegionEndpoint CNNorthWest1 { get; } = new RegionEndpoint("cn-northwest-1");
        
        /// <summary>
        /// The Europe (Frankfurt) endpoint.
        /// </summary>
        [Obsolete($"This property will be removed in future release. Use {nameof(EUCentral1)} instead.")]
        public static RegionEndpoint EUCenteral1 => EUCentral1;
        
        /// <summary>
        /// The Europe (Frankfurt) endpoint.
        /// </summary>
        public static RegionEndpoint EUCentral1 { get; } = new RegionEndpoint("eu-central-1");
        
        /// <summary>
        /// The Europe (Zurich) endpoint.
        /// </summary>
        [Obsolete($"This property will be removed in future release. Use {nameof(EUCentral2)} instead.")]
        public static RegionEndpoint EUCenteral2 => EUCentral2;
        
        /// <summary>
        /// The Europe (Zurich) endpoint.
        /// </summary>
        public static RegionEndpoint EUCentral2 { get; } = new RegionEndpoint("eu-central-2");
        
        /// <summary>
        /// The Europe (Ireland) endpoint.
        /// </summary>
        public static RegionEndpoint EUWest1 { get; } = new RegionEndpoint("eu-west-1");
        
        /// <summary>
        /// The Europe (London) endpoint.
        /// </summary>
        public static RegionEndpoint EUWest2 { get; } = new RegionEndpoint("eu-west-2");
        
        /// <summary>
        /// The Europe (Paris) endpoint.
        /// </summary>
        public static RegionEndpoint EUWest3 { get; } = new RegionEndpoint("eu-west-3");
        
        /// <summary>
        /// The Europe (Milan) endpoint.
        /// </summary>
        public static RegionEndpoint EUSouth1 { get; } = new RegionEndpoint("eu-south-1");
        
        /// <summary>
        /// The Europe (Spain) endpoint.
        /// </summary>
        public static RegionEndpoint EUSouth2 { get; } = new RegionEndpoint("eu-south-2");
        
        /// <summary>
        /// The Europe (Stockholm) endpoint.
        /// </summary>
        public static RegionEndpoint EUNorth1 { get; } = new RegionEndpoint("eu-north-1");
        
        /// <summary>
        /// The Middle East (Bahrain) endpoint.
        /// </summary>
        public static RegionEndpoint MESouth1 { get; } = new RegionEndpoint("me-south-1");
        
        /// <summary>
        /// The Middle East (UAE) endpoint.
        /// </summary>
        public static RegionEndpoint MECentral1 { get; } = new RegionEndpoint("me-central-1");
        
        /// <summary>
        /// The Israel (Tel Aviv) endpoint.
        /// </summary>
        public static RegionEndpoint ILCentral1 { get; } = new RegionEndpoint("il-central-1");
        
        /// <summary>
        /// The South America (São Paulo) endpoint.
        /// </summary>
        public static RegionEndpoint SAEast1 { get; } = new RegionEndpoint("sa-east-1");

        /// <summary>
        /// The Mexico (Central) endpoint.
        /// </summary>
        public static RegionEndpoint MXCentral1 { get; } = new RegionEndpoint("mx-central-1");

        /// <summary>
        /// The AWS GovCloud (US-East) endpoint.
        /// </summary>
        public static RegionEndpoint USGovEast1 { get; } = new RegionEndpoint("us-gov-east-1");
        
        /// <summary>
        /// The AWS GovCloud (US) endpoint.
        /// </summary>
        public static RegionEndpoint USGovWest1 { get; } = new RegionEndpoint("us-gov-west-1");
    }
}