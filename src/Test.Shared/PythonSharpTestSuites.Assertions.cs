namespace Test.Shared
{
    using System;
    using System.Threading.Tasks;

    public static partial class PythonSharpTestSuites
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertFalse(bool condition, string message)
        {
            if (condition) throw new InvalidOperationException(message);
        }

        private static void AssertNull(object? value, string label)
        {
            if (value != null) throw new InvalidOperationException("Expected " + label + " to be null but was '" + value + "'.");
        }

        private static void AssertNotNull(object? value, string label)
        {
            if (value == null) throw new InvalidOperationException("Expected " + label + " to be non-null.");
        }

        private static void AssertEqual(string? expected, string? actual, string label)
        {
            if (!String.Equals(expected, actual, StringComparison.Ordinal))
                throw new InvalidOperationException("Expected " + label + " to be '" + expected + "' but was '" + actual + "'.");
        }

        private static void AssertEqual(int expected, int actual, string label)
        {
            if (expected != actual)
                throw new InvalidOperationException("Expected " + label + " to be " + expected.ToString() + " but was " + actual.ToString() + ".");
        }

        private static void AssertEqual(bool expected, bool actual, string label)
        {
            if (expected != actual)
                throw new InvalidOperationException("Expected " + label + " to be " + expected.ToString() + " but was " + actual.ToString() + ".");
        }

        private static void AssertContains(string haystack, string needle, string label)
        {
            if (haystack == null || !haystack.Contains(needle, StringComparison.Ordinal))
                throw new InvalidOperationException("Expected " + label + " to contain '" + needle + "' but was '" + haystack + "'.");
        }

        private static void AssertNotNullOrEmpty(string? value, string label)
        {
            if (String.IsNullOrEmpty(value))
                throw new InvalidOperationException("Expected " + label + " to be non-empty.");
        }

        private static void AssertThrows<TException>(Action action, Action<TException>? validator = null) where TException : Exception
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            try
            {
                action();
            }
            catch (TException exception)
            {
                validator?.Invoke(exception);
                return;
            }
            catch (Exception other)
            {
                throw new InvalidOperationException(
                    "Expected exception of type " + typeof(TException).Name + " but caught " + other.GetType().Name + ": " + other.Message);
            }

            throw new InvalidOperationException("Expected exception of type " + typeof(TException).Name + " was not thrown.");
        }

        private static async Task AssertThrowsAsync<TException>(Func<Task> action, Action<TException>? validator = null) where TException : Exception
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            try
            {
                await action().ConfigureAwait(false);
            }
            catch (TException exception)
            {
                validator?.Invoke(exception);
                return;
            }
            catch (Exception other)
            {
                throw new InvalidOperationException(
                    "Expected exception of type " + typeof(TException).Name + " but caught " + other.GetType().Name + ": " + other.Message);
            }

            throw new InvalidOperationException("Expected exception of type " + typeof(TException).Name + " was not thrown.");
        }
    }
}
