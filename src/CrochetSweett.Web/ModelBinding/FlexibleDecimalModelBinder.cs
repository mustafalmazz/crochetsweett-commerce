using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrochetSweett.Web.ModelBinding;

/// <summary>
/// decimal / decimal? alanlarını kültürden bağımsız ve güvenli okur.
/// NEDEN: Admin tr-TR kültüründe çalışır; varsayılan binder "12.50" girdisini 1250 okur (nokta = binlik ayırıcı)
/// ve tarayıcının type="number" alanı her zaman nokta gönderir. Fiyatta bu sessiz bir para hatasıdır.
/// Kurallar: tek ayırıcı ("12.50" / "12,50") ondalıktır. İkisi birden varsa sondaki ondalık, öndeki binliktir
/// ("1.250,50" / "1,250.50"). Aynı ayırıcı birden çok kez geçiyorsa ("1.250.000") binliktir. Diğer her şey hata.
/// </summary>
public sealed class FlexibleDecimalModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var result = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (result == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, result);
        var raw = result.FirstValue;

        if (string.IsNullOrWhiteSpace(raw))
        {
            // Boş: decimal? için null, decimal için "zorunlu" hatası (binder mesajı yerelleştirilmiş).
            if (bindingContext.ModelMetadata.IsReferenceOrNullableType)
            {
                bindingContext.Result = ModelBindingResult.Success(null);
            }
            else
            {
                bindingContext.ModelState.TryAddModelError(
                    bindingContext.ModelName,
                    bindingContext.ModelMetadata.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(raw ?? string.Empty));
            }

            return Task.CompletedTask;
        }

        if (TryParse(raw, out var value))
        {
            bindingContext.Result = ModelBindingResult.Success(value);
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName,
                bindingContext.ModelMetadata.ModelBindingMessageProvider.ValueMustBeANumberAccessor(bindingContext.ModelMetadata.DisplayName ?? bindingContext.ModelName));
        }

        return Task.CompletedTask;
    }

    /// <summary>Yukarıdaki kurallarla ayrıştırır. Test edilebilir olsun diye public.</summary>
    public static bool TryParse(string? input, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        var dots = text.Count(c => c == '.');
        var commas = text.Count(c => c == ',');

        string normalized;
        if (dots > 0 && commas > 0)
        {
            var decimalSeparator = text.LastIndexOf('.') > text.LastIndexOf(',') ? '.' : ',';
            var groupSeparator = decimalSeparator == '.' ? ',' : '.';
            if (text.Count(c => c == decimalSeparator) != 1)
            {
                return false;
            }

            normalized = text.Replace(groupSeparator.ToString(), string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }
        else if (dots > 1 || commas > 1)
        {
            // "1.250.000" → binlik ayırıcı; gruplar 3 haneli olmalı.
            var separator = dots > 1 ? '.' : ',';
            var parts = text.Split(separator);
            if (parts.Skip(1).Any(p => p.Length != 3))
            {
                return false;
            }

            normalized = string.Concat(parts);
        }
        else
        {
            normalized = text.Replace(',', '.');
        }

        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}

public sealed class FlexibleDecimalModelBinderProvider : IModelBinderProvider
{
    private static readonly FlexibleDecimalModelBinder Binder = new();

    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var type = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return type == typeof(decimal) ? Binder : null;
    }
}
