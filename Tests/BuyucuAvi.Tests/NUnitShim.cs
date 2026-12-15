using System;
using System.Collections.Generic;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class TestFixtureAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public sealed class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void Fail(string message)
        {
            throw new AssertionException(message ?? "Assertion failed.");
        }

        public static void IsTrue(bool condition, string message = null)
        {
            if (!condition) throw new AssertionException(message ?? "Expected true, but was false.");
        }

        public static void IsFalse(bool condition, string message = null)
        {
            if (condition) throw new AssertionException(message ?? "Expected false, but was true.");
        }

        public static void IsNotNull(object obj, string message = null)
        {
            if (obj == null) throw new AssertionException(message ?? "Expected non-null value.");
        }

        public static void IsNull(object obj, string message = null)
        {
            if (obj != null) throw new AssertionException(message ?? "Expected null value.");
        }

        public static void AreEqual(object expected, object actual, string message = null)
        {
            if (!Equals(expected, actual))
            {
                throw new AssertionException(message ?? $"Expected: {expected}, Actual: {actual}");
            }
        }

        public static void AreEqual(float expected, float actual, float delta, string message = null)
        {
            if (float.IsNaN(actual) || Math.Abs(expected - actual) > delta)
            {
                throw new AssertionException(message ?? $"Expected: {expected} +/- {delta}, Actual: {actual}");
            }
        }

        public static void AreNotEqual(object notExpected, object actual, string message = null)
        {
            if (Equals(notExpected, actual))
            {
                throw new AssertionException(message ?? $"Expected value different from: {notExpected}");
            }
        }

        public static void Greater<T>(T actual, T expected, string message = null) where T : IComparable<T>
        {
            if (Comparer<T>.Default.Compare(actual, expected) <= 0)
            {
                throw new AssertionException(message ?? $"Expected > {expected}, Actual: {actual}");
            }
        }

        public static void GreaterOrEqual<T>(T actual, T expected, string message = null) where T : IComparable<T>
        {
            if (Comparer<T>.Default.Compare(actual, expected) < 0)
            {
                throw new AssertionException(message ?? $"Expected >= {expected}, Actual: {actual}");
            }
        }

        public static void Less<T>(T actual, T expected, string message = null) where T : IComparable<T>
        {
            if (Comparer<T>.Default.Compare(actual, expected) >= 0)
            {
                throw new AssertionException(message ?? $"Expected < {expected}, Actual: {actual}");
            }
        }

        public static void LessOrEqual<T>(T actual, T expected, string message = null) where T : IComparable<T>
        {
            if (Comparer<T>.Default.Compare(actual, expected) > 0)
            {
                throw new AssertionException(message ?? $"Expected <= {expected}, Actual: {actual}");
            }
        }

        public static TException Throws<TException>(Action code, string message = null) where TException : Exception
        {
            try
            {
                code();
            }
            catch (TException ex)
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new AssertionException(
                    message ?? $"Expected exception {typeof(TException).Name}, but threw {ex.GetType().Name}: {ex.Message}");
            }

            throw new AssertionException(
                message ?? $"Expected exception {typeof(TException).Name}, but no exception was thrown.");
        }
    }
}
