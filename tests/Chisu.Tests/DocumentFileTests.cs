using System.Text;

namespace Chisu.Tests;

/// <summary>验证磁盘上的实际字节及版本冲突处理，防止只检查预览文本而遗漏编码变化。</summary>
public sealed class DocumentFileTests : TestWorkspace
{
    [Fact]
    public void EmptyDocumentCanBeEditedAndUnchangedReadIsSkipped()
    {
        var blank = Reader.Create(Note, "");
        Assert.Null(Reader.Read(Note, blank.Revision));
        var saved = Reader.Save(Note, blank.Revision, "# 标题");
        var current = Reader.Read(Note, blank.Revision);
        Assert.Equal("# 标题", current?.Source);
        Assert.Equal(saved.Revision, current?.Revision);
    }

    [Fact]
    public void OpenPathRemainsReservedAfterExternalMove()
    {
        var old = Reader.Create(Note, "原文");
        File.Move(Note, Note + ".bak");
        Assert.Throws<IOException>(() => Reader.Create(Note, "另一篇", [old.Path]));
        Assert.False(File.Exists(Note));
        Assert.Equal("原文", File.ReadAllText(Note + ".bak"));
        Assert.Equal("另一篇", Reader.Create(Note, "另一篇", []).Source);
    }

    [Fact]
    public void DuplicateCreatePreservesOriginal()
    {
        Reader.Create(Note, "原文");
        Assert.Throws<IOException>(() => Reader.Create(Note, "重复"));
        Assert.Equal("原文", File.ReadAllText(Note));
    }

    [Fact]
    public void StaleSavePreservesExternalEdit()
    {
        var original = Reader.Create(Note, "原文");
        File.WriteAllText(Note, "外部修改");
        Assert.Throws<IOException>(() => Reader.Save(Note, original.Revision, "本地修改"));
        Assert.Equal("外部修改", File.ReadAllText(Note));
        Assert.Empty(Directory.GetFiles(Shelf, "*.tmp"));
    }

    [Theory]
    // 代码页依次覆盖 UTF-8、UTF-16 和 UTF-32，后两组分别验证小端和大端字节序。
    [InlineData(65001, false)]
    [InlineData(65001, true)]
    [InlineData(1200, true)]
    [InlineData(1201, true)]
    [InlineData(12000, true)]
    [InlineData(12001, true)]
    public void SavePreservesEncodingBomAndMixedLineEndings(int codePage, bool bom)
    {
        Encoding encoding = codePage == 65001 ? new UTF8Encoding(bom) : Encoding.GetEncoding(codePage);
        File.WriteAllText(Note, "甲\r\n乙\n丙", encoding);
        var original = Reader.Read(Note)!;
        Reader.Save(Note, original.Revision, "甲\n乙\n丁");
        var expected = encoding.GetPreamble().Concat(encoding.GetBytes("甲\r\n乙\n丁"));
        Assert.Equal(expected, File.ReadAllBytes(Note));
    }

    [Fact]
    public void InvalidUtf8IsRejected()
    {
        File.WriteAllBytes(Note, [239, 187, 191, 255]);
        Assert.Throws<DecoderFallbackException>(() => Reader.Read(Note));
    }

    [Fact]
    public void DocumentOverEightMiBIsRejected()
    {
        using (var file = File.Create(Note)) file.SetLength(8 * 1024 * 1024 + 1);
        Assert.Throws<IOException>(() => Reader.Read(Note));
    }
}
