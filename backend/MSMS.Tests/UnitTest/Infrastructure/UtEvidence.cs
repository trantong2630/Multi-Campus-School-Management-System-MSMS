using System.Text.Json;
using MSMS.Api.Common.Errors;
using Xunit.Abstractions;

namespace MSMS.Tests.UnitTest.Infrastructure;

/// <summary>Loại test case theo Report-5.1: N (Normal), A (Abnormal), B (Boundary).</summary>
public static class UtType
{
    public const string N = "Normal";
    public const string A = "Abnormal";
    public const string B = "Boundary";
}

/// <summary>
/// Một test case của Report-5.1. Tên hiển thị trong Test Explorer và báo cáo HTML: "UTC001 [Normal] mô tả".
/// </summary>
public class UtFactAttribute : FactAttribute
{
    public UtFactAttribute(string id, string type, string title)
    {
        DisplayName = $"{id} [{type}] {title}";
    }
}

/// <summary>
/// Test case cần SQL Server (sequence sinh mã hồ sơ chỉ có trên SQL Server): chạy trên DB tạm qua <see cref="UtEnv.CreateSqlServerAsync"/>.
/// Máy chưa đặt MSMS_TEST_SQLSERVER (hoặc MSMS_IAM_SQLSERVER) thì bỏ qua kèm lý do.
/// </summary>
public sealed class UtSqlFactAttribute : UtFactAttribute
{
    public UtSqlFactAttribute(string id, string type, string title) : base(id, type, title)
    {
        if (UtEnv.SqlServer is null)
            Skip = "Cần SQL Server: chưa đặt biến môi trường MSMS_TEST_SQLSERVER (chuỗi kết nối, không cần tên DB).";
    }
}

/// <summary>
/// Ghi Pre-conditions / Input / Expected / Actual của từng test case ra output của test
/// (xem trong Test Explorer và trong TestResults/UnitTestReport.html) để làm evidence.
/// </summary>
public sealed class UtEvidence(ITestOutputHelper output)
{
    public void Case(string preConditions, string input, string expected)
    {
        output.WriteLine($"Pre-conditions : {preConditions}");
        output.WriteLine($"Input          : {input}");
        output.WriteLine($"Expected       : {expected}");
    }

    public void Actual(string actual) => output.WriteLine($"Actual         : {actual}");

    public void Actual(string label, object? value) => Actual($"{label} = {Format(value)}");

    public void Note(string note) => output.WriteLine($"Note           : {note}");

    /// <summary>Chạy thao tác, ghi kết quả thực tế, và kiểm tra ApiException đúng mã HTTP và message.</summary>
    public async Task<ApiException> ThrowsAsync(int status, string message, Func<Task> act, string? code = null)
    {
        var ex = await Record.ExceptionAsync(act);
        return Check(ex, status, message, code);
    }

    public ApiException Throws(int status, string message, Action act, string? code = null)
    {
        var ex = Record.Exception(act);
        return Check(ex, status, message, code);
    }

    /// <summary>Chạy thao tác mong đợi thành công; ghi lại kết quả hoặc lỗi bất ngờ.</summary>
    public async Task<T> ReturnsAsync<T>(Func<Task<T>> act)
    {
        try
        {
            var result = await act();
            Actual($"Return: {Format(result)}");
            return result;
        }
        catch (Exception ex)
        {
            Actual($"Exception (unexpected): {Describe(ex)}");
            throw;
        }
    }

    public async Task SucceedsAsync(Func<Task> act)
    {
        try
        {
            await act();
            Actual("Return: completed without exception");
        }
        catch (Exception ex)
        {
            Actual($"Exception (unexpected): {Describe(ex)}");
            throw;
        }
    }

    public T Returns<T>(Func<T> act)
    {
        try
        {
            var result = act();
            Actual($"Return: {Format(result)}");
            return result;
        }
        catch (Exception ex)
        {
            Actual($"Exception (unexpected): {Describe(ex)}");
            throw;
        }
    }

    private ApiException Check(Exception? ex, int status, string message, string? code)
    {
        Actual(ex is null ? "Return: no exception" : $"Exception: {Describe(ex)}");
        var api = Assert.IsType<ApiException>(ex);
        Assert.Equal(status, api.StatusCode);
        if (code is not null) Assert.Equal(code, api.Code);
        AssertMessage(message, api.Message);
        return api;
    }

    /// <summary>
    /// Message trong Excel bị rút gọn bằng "..." (phần đầu/đuôi hoặc giá trị động ở giữa).
    /// Mỗi đoạn giữa các dấu "..." phải xuất hiện theo đúng thứ tự trong message thực tế.
    /// </summary>
    public static void AssertMessage(string expected, string actual)
    {
        var parts = expected.Replace("…", "...").Split("...", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var from = 0;
        foreach (var part in parts)
        {
            var at = actual.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"Message thực tế \"{actual}\" không chứa \"{part}\" (mong đợi theo Excel: \"{expected}\").");
            from = at + part.Length;
        }
    }

    private static string Describe(Exception ex) => ex is ApiException a
        ? $"{a.StatusCode} {a.Code} \"{a.Message}\""
        : $"{ex.GetType().Name}: {ex.Message}";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Format(object? value) => value switch
    {
        null => "null",
        string s => $"\"{s}\"",
        bool or int or long or decimal or double or DateOnly or DateTime or TimeOnly or Enum => value.ToString()!,
        _ => Serialize(value),
    };

    private static string Serialize(object value)
    {
        try
        {
            var text = JsonSerializer.Serialize(value, Json);
            return text.Length > 1500 ? text[..1500] + "…" : text;
        }
        catch
        {
            return value.ToString() ?? "";
        }
    }
}

/// <summary>Lớp cơ sở cho mọi test class: có <see cref="E"/> để ghi evidence.</summary>
public abstract class UtTest(ITestOutputHelper output)
{
    protected UtEvidence E { get; } = new(output);
}
