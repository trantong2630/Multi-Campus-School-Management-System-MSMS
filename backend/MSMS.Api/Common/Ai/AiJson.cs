using System.Text.Json;

namespace MSMS.Api.Common.Ai;

/// <summary>Cách đọc JSON do AI viết: bỏ qua dấu phẩy thừa cuối danh sách và chú thích, lỗi cú pháp nhỏ AI hay mắc khi trả lời dài.</summary>
public static class AiJson
{
    public static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
}
