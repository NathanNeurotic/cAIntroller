using System;
using System.Collections.Generic;

static class TestRunner
{
    static int passed = 0;
    static int failed = 0;

    static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    static void AssertEqual<T>(T expected, T actual, string msg)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(msg + " (expected: " + expected + ", actual: " + actual + ")");
    }

    static void Run(string name, Action test)
    {
        try
        {
            test();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + e.GetBaseException().Message);
        }
    }

    static void TestScaffoldSanity()
    {
        Assert(true, "sanity");
        AssertEqual(4, 2 + 2, "math");
    }

    static int Main(string[] args)
    {
        Run("TestScaffoldSanity", TestScaffoldSanity);
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
