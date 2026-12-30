using System.Linq.Expressions;
using EfficientDynamoDb.Converters;
using EfficientDynamoDb.FluentCondition.Core;
using EfficientDynamoDb.FluentCondition.Factories;
using EfficientDynamoDb.Internal.Constants;
using EfficientDynamoDb.Internal.Core;

namespace EfficientDynamoDb.FluentCondition.Operators.Common
{
    internal sealed class FilterContains<TEntity, TProperty> : FilterBase<TEntity>
    {
        private TProperty _value;

        public FilterContains(Expression expression, TProperty value) : base(expression)
        {
            _value = value;
        }

        internal override void WriteExpressionStatement(ref NoAllocStringBuilder builder, ref int valuesCount, DdbExpressionVisitor visitor)
        {
            // "contains (#a, :v0)"
            
            visitor.Visit<TEntity>(Expression);

            builder.Append("contains (");
            builder.Append(visitor.Builder);
            builder.Append(",:v");
            builder.Append(valuesCount++);
            builder.Append(')');
        }

        internal override void WriteAttributeValues(in DdbWriter writer, DynamoDbContextMetadata metadata, ref int valuesCount, DdbExpressionVisitor visitor)
        {
            var builder = new NoAllocStringBuilder(stackalloc char[PrimitiveLengths.Int + 2], false);

            builder.Append(":v");
            builder.Append(valuesCount++);
            
            writer.JsonWriter.WritePropertyName(builder.GetBuffer());
            
            visitor.Visit<TEntity>(Expression);

            var converter = (DdbConverter<TProperty>) (visitor.ClassInfo.ConverterBase.ElementConverter ?? visitor.ClassInfo.ConverterBase);
            converter.Write(in writer, ref _value);
        }
    }
    
    internal sealed class FilterContains<TEntity> : FilterBase<TEntity>
    {
        private readonly Expression _valueExpression;
        private readonly bool _useValueSize;

        public FilterContains(Expression expression, Expression valueExpression, bool useValueSize) : base(expression)
        {
            _valueExpression = valueExpression;
            _useValueSize = useValueSize;
        }

        internal override void WriteExpressionStatement(ref NoAllocStringBuilder builder, ref int valuesCount, DdbExpressionVisitor visitor)
        {
            // "contains (#a,#b)"
            
            visitor.Visit<TEntity>(Expression);
            
            builder.Append("contains (");
            builder.Append(visitor.Builder);
            builder.Append(",");

            visitor.Visit<TEntity>(_valueExpression);
            WriteEncodedExpressionName(visitor.Builder, _useValueSize, ref builder);
            builder.Append(')');
        }

        internal override void WriteAttributeValues(in DdbWriter writer, DynamoDbContextMetadata metadata, ref int valuesCount, DdbExpressionVisitor visitor)
        {
            // Do nothing
        }
    }
}