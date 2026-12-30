using System;
using System.Globalization;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.DocumentModel;

namespace EfficientDynamoDb.Internal.Converters.Primitives.Numbers
{
    internal abstract class NumberDdbConverter<T> : DdbConverter<T> where T : struct, IFormattable
    {
        protected NumberDdbConverter() : base(true)
        {
        }

        public sealed override AttributeValue Write(ref T value) => new NumberAttributeValue(value.ToString()!);

        public string WriteStringValue(ref T value) => value.ToString(null, CultureInfo.InvariantCulture);
    }
}