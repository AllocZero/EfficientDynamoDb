using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Metadata;

namespace EfficientDynamoDb.FluentCondition.Factories
{
    internal sealed class DdbExpressionVisitor : ExpressionVisitor
    {
        private readonly DynamoDbContextMetadata _metadata;
        private readonly StringBuilder _builder = new StringBuilder();
        private readonly List<string> _cachedAttributeNames = new List<string>();

        public IReadOnlyList<string> CachedAttributeNames => _cachedAttributeNames;

        public StringBuilder Builder => _builder;

        public DynamoDbContextMetadata Metadata => _metadata;
        
        public DdbClassInfo ClassInfo { get; private set; } = null!;

        public DdbExpressionVisitor(DynamoDbContextMetadata metadata)
        {
            _metadata = metadata;
        }

        public void Visit<TEntity>(Expression expression)
        {
            var entityType = typeof(TEntity);
            ClassInfo = _metadata.GetOrAddClassInfo(entityType);

            _builder.Clear();

            Visit(expression);
        }

        public void Visit(DdbClassInfo classInfo, Expression expression)
        {
            ClassInfo = classInfo;

            _builder.Clear();

            Visit(expression);
        }

        public void VisitAttribute(string attributeName)
        {
            _cachedAttributeNames.Add(attributeName);
        }

        public void Clear()
        {
            _builder.Clear();
            _cachedAttributeNames.Clear();
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression is ConstantExpression constantExpression && node.Member is FieldInfo fieldInfo)
            {
                var value = fieldInfo.GetValue(constantExpression.Value);
                _builder.Append(value);

                return node;
            }

            if (node.Expression!.NodeType != ExpressionType.Parameter)
                Visit(node.Expression);

            if (_builder.Length > 0)
                _builder.Append('.');

            _builder.Append("#f");
            _builder.Append(_cachedAttributeNames!.Count);

            if (!ClassInfo.PropertiesMap.TryGetValue(node.Member.Name, out var ddbPropertyInfo))
                throw new DdbException(
                    $"Property {node.Member.Name} does not exist in entity {ClassInfo.Type.Name} or it's not marked by {nameof(DynamoDbPropertyAttribute)} attribute");
            
            _cachedAttributeNames.Add(ddbPropertyInfo.AttributeName);
            ClassInfo = ddbPropertyInfo.RuntimeClassInfo;

            return node;
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.ArrayIndex)
            {
                Visit(node.Left);

                _builder.Append('[');
                Visit(node.Right);
                _builder.Append(']');
                
                ClassInfo = ClassInfo.ElementClassInfo!;
            }

            return node;
        }

        protected override Expression VisitIndex(IndexExpression node)
        {
            VisitIndexer(node.Object!, node.Arguments);

            return node;
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            _builder.Append(node.Value);
            
            return node;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.IsSpecialName && node.Method.Name == "get_Item")
                VisitIndexer(node.Object!, node.Arguments);

            return node;
        }

        private void VisitIndexer(Expression instance, ReadOnlyCollection<Expression> arguments)
        {
            Visit(instance);

            var argument = arguments.Count == 1 ? GetIndexerArgument(arguments[0]) : null;

            if ((ClassInfo.ClassType & DdbClassType.Dictionary) != 0)
            {
                if (argument == null)
                    throw new DdbException("Dictionary key can't be null in an expression.");

                if (_builder.Length > 0)
                    _builder.Append('.');

                // A key can contain characters that aren't allowed in an expression, so it's always replaced with a placeholder
                _builder.Append("#f");
                _builder.Append(_cachedAttributeNames.Count);
                _cachedAttributeNames.Add(ClassInfo.ConverterBase.GetDictionaryKeyName(argument));
            }
            else
            {
                if (argument is not (int or long))
                    throw new DdbException($"Only integer indexes are supported in expressions for type {ClassInfo.Type.Name}.");

                _builder.Append('[');
                _builder.Append(argument);
                _builder.Append(']');
            }

            ClassInfo = ClassInfo.ElementClassInfo!;
        }

        private static object? GetIndexerArgument(Expression expression)
        {
            switch (expression)
            {
                case ConstantExpression constant:
                    return constant.Value;
                case MemberExpression { Member: FieldInfo field, Expression: null or ConstantExpression } member:
                    return field.GetValue((member.Expression as ConstantExpression)?.Value);
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion:
                {
                    var value = GetIndexerArgument(conversion.Operand);
                    if (conversion.Type.IsInstanceOfType(value))
                        return value;

                    // Widening integer conversions never lose data, so they don't need the interpreter
                    switch (value)
                    {
                        case byte or short or int when conversion.Type == typeof(long):
                            return Convert.ToInt64(value);
                        case byte or short when conversion.Type == typeof(int):
                            return Convert.ToInt32(value);
                    }

                    // Interpretation is slow, but it's only needed when the argument has a different type than the indexer parameter
                    var body = Expression.Convert(conversion.Update(Expression.Constant(value, conversion.Operand.Type)), typeof(object));
                    return Expression.Lambda<Func<object?>>(body).Compile(true)();
                }
                default:
                    throw new DdbException(
                        $"Indexer argument '{expression}' is not supported in expressions. Only literals, constants, fields, and variables can be used, so save the value to a local variable first.");
            }
        }
    }
}