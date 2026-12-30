using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using NUnit.Framework;

namespace EfficientDynamoDb.Tests.FluentCondition
{
    /// <summary>
    /// Finds operators that no test case calls, so a new operator can't be added without a test.
    /// </summary>
    internal sealed class OperatorCalls : ExpressionVisitor
    {
        private readonly List<MethodInfo> _methods = new List<MethodInfo>();

        /// <param name="operators">The interface that declares the operators.</param>
        /// <param name="testCases">Test cases with the expression that calls the operators as the first argument.</param>
        public static string[] FindMissing(Type operators, IEnumerable<TestCaseData> testCases)
        {
            var calls = new OperatorCalls();
            foreach (var testCase in testCases)
                calls.Visit((Expression) testCase.Arguments[0]!);

            return operators.GetMethods()
                .Where(x => !calls._methods.Any(x.HasSameMetadataDefinitionAs))
                .Select(x => x.ToString()!)
                .ToArray();
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            _methods.Add(node.Method);
            return base.VisitMethodCall(node);
        }
    }
}
