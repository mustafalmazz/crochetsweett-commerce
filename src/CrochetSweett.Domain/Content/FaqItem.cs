using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Content;

/// <summary>Sıkça sorulan soru. İki dilde de soru ve cevap zorunludur (vitrin iki dilde aynı listeyi gösterir).</summary>
public sealed class FaqItem : Entity, IAuditable
{
    public const int QuestionMaxLength = 300;
    public const int AnswerMaxLength = 4000;

    private FaqItem()
    {
        Question = LocalizedText.Empty;
        Answer = LocalizedText.Empty;
    }

    public LocalizedText Question { get; private set; }

    public LocalizedText Answer { get; private set; }

    public int SortOrder { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static FaqItem Create(LocalizedText question, LocalizedText answer, int sortOrder)
    {
        var item = new FaqItem();
        item.Update(question, answer, sortOrder);
        return item;
    }

    /// <summary>Sıra numarasını değiştirir (yukarı/aşağı taşıma için).</summary>
    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    public void Update(LocalizedText question, LocalizedText answer, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        if (!question.IsComplete || !answer.IsComplete)
        {
            throw new DomainException("Soru ve cevabı Türkçe ve İngilizce olarak yazın.");
        }

        if (question.Tr.Length > QuestionMaxLength || question.En.Length > QuestionMaxLength)
        {
            throw new DomainException($"Soru en fazla {QuestionMaxLength} karakter olabilir.");
        }

        if (answer.Tr.Length > AnswerMaxLength || answer.En.Length > AnswerMaxLength)
        {
            throw new DomainException($"Cevap en fazla {AnswerMaxLength:N0} karakter olabilir.");
        }

        Question = question;
        Answer = new LocalizedText(Text.Normalize(answer.En), Text.Normalize(answer.Tr));
        SortOrder = sortOrder;
    }
}
