using System.Text.Json;
using EfficientDynamoDb.DocumentModel;

namespace EfficientDynamoDb.Internal.Constants
{
    internal static class DdbEncodedNames
    {
        public static readonly JsonEncodedText String = JsonEncodedText.Encode(DdbTypeNames.String);
        public static readonly JsonEncodedText Number = JsonEncodedText.Encode(DdbTypeNames.Number);
        public static readonly JsonEncodedText NumberSet = JsonEncodedText.Encode(DdbTypeNames.NumberSet);
        public static readonly JsonEncodedText StringSet = JsonEncodedText.Encode(DdbTypeNames.StringSet);
        public static readonly JsonEncodedText Bool = JsonEncodedText.Encode(DdbTypeNames.Bool);
        public static readonly JsonEncodedText List = JsonEncodedText.Encode(DdbTypeNames.List);
        public static readonly JsonEncodedText Map = JsonEncodedText.Encode(DdbTypeNames.Map);
        public static readonly JsonEncodedText Null = JsonEncodedText.Encode(DdbTypeNames.Null);
        public static readonly JsonEncodedText Binary = JsonEncodedText.Encode(DdbTypeNames.Binary);
        public static readonly JsonEncodedText BinarySet = JsonEncodedText.Encode(DdbTypeNames.BinarySet);

        public static readonly JsonEncodedText TableName = JsonEncodedText.Encode("TableName");
        public static readonly JsonEncodedText Item = JsonEncodedText.Encode("Item");
        public static readonly JsonEncodedText Key = JsonEncodedText.Encode("Key");
        public static readonly JsonEncodedText Keys = JsonEncodedText.Encode("Keys");
        public static readonly JsonEncodedText RequestItems = JsonEncodedText.Encode("RequestItems");
        public static readonly JsonEncodedText PutRequest = JsonEncodedText.Encode("PutRequest");
        public static readonly JsonEncodedText DeleteRequest = JsonEncodedText.Encode("DeleteRequest");
        public static readonly JsonEncodedText UpdateExpression = JsonEncodedText.Encode("UpdateExpression");
        public static readonly JsonEncodedText ConditionExpression = JsonEncodedText.Encode("ConditionExpression");
        public static readonly JsonEncodedText KeyConditionExpression = JsonEncodedText.Encode("KeyConditionExpression");
        public static readonly JsonEncodedText FilterExpression = JsonEncodedText.Encode("FilterExpression");
        public static readonly JsonEncodedText ProjectionExpression = JsonEncodedText.Encode("ProjectionExpression");
        public static readonly JsonEncodedText ExpressionAttributeNames = JsonEncodedText.Encode("ExpressionAttributeNames");
        public static readonly JsonEncodedText ExpressionAttributeValues = JsonEncodedText.Encode("ExpressionAttributeValues");
    }
}
