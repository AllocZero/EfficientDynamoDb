using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading;
using EfficientDynamoDb.Attributes;
using EfficientDynamoDb.Exceptions;
using EfficientDynamoDb.Internal.Metadata;

namespace EfficientDynamoDb.FluentCondition.Factories
{
    internal sealed class DdbExpressionVisitor
    {
        private static readonly DdbExpressionVisitor?[] Pool = new DdbExpressionVisitor?[Math.Min(Environment.ProcessorCount * 2, 32)];

        private DynamoDbContextMetadata _metadata;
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

        public static DdbExpressionVisitor Rent(DynamoDbContextMetadata metadata)
        {
            var pool = Pool;
            for (var i = 0; i < pool.Length; i++)
            {
                var item = pool[i];
                if (item != null && Interlocked.CompareExchange(ref pool[i], null, item) == item)
                {
                    item._metadata = metadata;
                    return item;
                }
            }

            return new DdbExpressionVisitor(metadata);
        }

        public static void Return(DdbExpressionVisitor visitor)
        {
            visitor._builder.Clear();
            visitor._cachedAttributeNames.Clear();
            visitor._metadata = null!;
            visitor.ClassInfo = null!;

            var pool = Pool;
            for (var i = 0; i < pool.Length; i++)
            {
                if (pool[i] == null && Interlocked.CompareExchange(ref pool[i], visitor, null) == null)
                    return;
            }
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

        private void Visit(Expression? node)
        {
            if (node == null)
                return;

            switch (node.NodeType)
            {
                case ExpressionType.Lambda:
                    Visit(((LambdaExpression) node).Body);
                    break;
                case ExpressionType.MemberAccess:
                    VisitMember((MemberExpression) node);
                    break;
                case ExpressionType.ArrayIndex:
                    VisitBinary((BinaryExpression) node);
                    break;
                case ExpressionType.Index:
                    VisitIndex((IndexExpression) node);
                    break;
                case ExpressionType.Constant:
                    VisitConstant((ConstantExpression) node);
                    break;
                case ExpressionType.Call:
                    VisitMethodCall((MethodCallExpression) node);
                    break;
                case ExpressionType.Convert:
                case ExpressionType.ConvertChecked:
                case ExpressionType.Quote:
                    Visit(((UnaryExpression) node).Operand);
                    break;
            }
        }

        private void VisitArguments(ReadOnlyCollection<Expression> arguments)
        {
            for (var i = 0; i < arguments.Count; i++)
                Visit(arguments[i]);
        }

        private void VisitMember(MemberExpression node)
        {
            if (node.Expression is ConstantExpression constantExpression && node.Member is FieldInfo fieldInfo)
            {
                var value = fieldInfo.GetValue(constantExpression.Value);
                _builder.Append(value);
                return;
            }

            if (node.Expression!.NodeType != ExpressionType.Parameter)
                Visit(node.Expression);

            if (_builder.Length > 0)
                _builder.Append('.');

            _builder.Append("#f");
            _builder.Append(_cachedAttributeNames.Count);

            if (!ClassInfo.PropertiesMap.TryGetValue(node.Member.Name, out var ddbPropertyInfo))
                throw new DdbException(
                    $"Property {node.Member.Name} does not exist in entity {ClassInfo.Type.Name} or it's not marked by {nameof(DynamoDbPropertyAttribute)} attribute");

            _cachedAttributeNames.Add(ddbPropertyInfo.AttributeName);
            ClassInfo = ddbPropertyInfo.RuntimeClassInfo;
        }

        private void VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.ArrayIndex)
            {
                Visit(node.Left);

                _builder.Append('[');
                Visit(node.Right);
                _builder.Append(']');

                ClassInfo = ClassInfo.ElementClassInfo!;
            }
        }

        private void VisitIndex(IndexExpression node)
        {
            if (node.Object!.NodeType != ExpressionType.Parameter)
                Visit(node.Object);

            _builder.Append('[');
            VisitArguments(node.Arguments);
            _builder.Append(']');

            ClassInfo = ClassInfo.ElementClassInfo!;
        }

        private void VisitConstant(ConstantExpression node)
        {
            _builder.Append(node.Value);
        }

        private void VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.IsSpecialName && node.Method.Name == "get_Item")
            {
                Visit(node.Object);

                if ((ClassInfo.ClassType & DdbClassType.Dictionary) != 0)
                {
                    _builder.Append('.');
                    VisitArguments(node.Arguments);
                }
                else
                {
                    _builder.Append('[');
                    VisitArguments(node.Arguments);
                    _builder.Append(']');
                }

                ClassInfo = ClassInfo.ElementClassInfo!;
            }
        }
    }
}
