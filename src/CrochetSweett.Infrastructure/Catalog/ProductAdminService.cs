using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;

namespace CrochetSweett.Infrastructure.Catalog;

// GÖREV: developer ajanı dolduracak. Kalıp: CategoryAdminService + RowVersions.
// Bağımlılıklar: (AppDbContext db, IImageService images, ILogger<ProductAdminService> logger) — birincil kurucuya eklenecek.
internal sealed partial class ProductAdminService : IProductAdminService
{
    public Task<IReadOnlyList<ProductListItem>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<ProductEditView?> GetAsync(int id, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> CreateDraftAsync(ProductCreateInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> UpdateDetailsAsync(int id, ProductDetailsInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> SetPricesAsync(int id, ProductPricesInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> AddImageAsync(int id, Stream content, string fileName, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> UpdateImageAltAsync(int id, int imageId, ImageAltInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> RemoveImageAsync(int id, int imageId, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> MoveImageAsync(int id, int imageId, MoveDirection direction, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> AddOptionGroupAsync(int id, OptionGroupInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> UpdateOptionGroupAsync(int id, int groupId, OptionGroupInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> RemoveOptionGroupAsync(int id, int groupId, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> AddOptionValueAsync(int id, int groupId, OptionValueInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> UpdateOptionValueAsync(int id, int groupId, int valueId, OptionValueInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> RemoveOptionValueAsync(int id, int groupId, int valueId, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<OperationResult> ChangeStatusAsync(int id, ProductStatusChange change, string version, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
