using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EVServiceCenter.Application.Interfaces;
using EVServiceCenter.Application.Models.Requests;
using EVServiceCenter.Application.Models.Responses;
using EVServiceCenter.Domain.Entities;
using EVServiceCenter.Domain.Interfaces;

namespace EVServiceCenter.Application.Service
{
    public class PartService : IPartService
    {
        private readonly IPartRepository _partRepository;
        private readonly IInventoryRepository _inventoryRepository;
        // Removed: IServicePartRepository _servicePartRepository;

        public PartService(IPartRepository partRepository, IInventoryRepository inventoryRepository)
        {
            _partRepository = partRepository;
            _inventoryRepository = inventoryRepository;
        }

        public async Task<PartListResponse> GetAllPartsAsync(int pageNumber = 1, int pageSize = 10, string? searchTerm = null, bool? isActive = null)
        {
            try
            {
                var parts = await _partRepository.GetAllPartsAsync();

                // Filtering
                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    parts = parts.Where(p =>
                        p.PartNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                        p.PartName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                        p.Brand.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                    ).ToList();
                }

                if (isActive.HasValue)
                {
                    parts = parts.Where(p => p.IsActive == isActive.Value).ToList();
                }

                // Pagination
                var totalCount = parts.Count;
                var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
                var paginatedParts = parts.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();

                var partResponses = paginatedParts.Select(p => MapToPartResponse(p)).ToList();

                return new PartListResponse
                {
                    Parts = partResponses,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TotalPages = totalPages,
                    TotalCount = totalCount
                };
            }
            catch (Exception ex)
            {
                throw new Exception($"Lỗi khi lấy danh sách phụ tùng: {ex.Message}");
            }
        }

        public async Task<PartResponse> UpdatePartAsync(int partId, UpdatePartRequest request)
        {
            try
            {
                var part = await _partRepository.GetPartByIdAsync(partId);
                if (part == null) throw new ArgumentException("Phụ tùng không tồn tại.");

                // Không cho phép đổi PartNumber khi update
                // Chỉ cập nhật các trường còn lại
                part.PartName = request.PartName?.Trim() ?? string.Empty;
                part.Brand = request.Brand?.Trim() ?? string.Empty;
                part.Price = request.UnitPrice;
                part.ImageUrl = request.ImageUrl?.Trim();
                part.IsActive = request.IsActive;

                await _partRepository.UpdatePartAsync(part);

                return MapToPartResponse(part);
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new Exception($"Lỗi khi cập nhật phụ tùng: {ex.Message}");
            }
        }

        public async Task<PartResponse> GetPartByIdAsync(int partId)
        {
            try
            {
                var part = await _partRepository.GetPartByIdAsync(partId);
                if (part == null)
                    throw new ArgumentException("Phụ tùng không tồn tại.");

                // Calculate total stock across all inventories
                var allInventories = await _inventoryRepository.GetAllInventoriesAsync();
                var totalStock = allInventories
                    .SelectMany(inv => inv.InventoryParts)
                    .Where(ip => ip.PartId == partId)
                    .Sum(ip => ip.CurrentStock);

                return MapToPartResponse(part, totalStock);
            }
            catch (ArgumentException)
            {
                throw; // Rethrow validation errors
            }
            catch (Exception ex)
            {
                throw new Exception($"Lỗi khi lấy thông tin phụ tùng: {ex.Message}");
            }
        }

        public async Task<PartResponse> CreatePartAsync(CreatePartRequest request)
        {
            try
            {
                // Validate request
                await ValidateCreatePartRequestAsync(request);

                // Create part entity
                var part = new Part
                {
                    PartNumber = request.PartNumber.Trim().ToUpper(),
                    PartName = request.PartName.Trim(),
                    Brand = request.Brand.Trim(),
                    Price = request.UnitPrice,
                    ImageUrl = request.ImageUrl?.Trim(),
                    IsActive = request.IsActive,
                    CreatedAt = DateTime.UtcNow
                };

                // Save part
                var createdPart = await _partRepository.CreatePartAsync(part);

                return MapToPartResponse(createdPart);
            }
            catch (ArgumentException)
            {
                throw; // Rethrow validation errors
            }
            catch (Exception ex)
            {
                throw new Exception($"Lỗi khi tạo phụ tùng: {ex.Message}");
            }
        }

        // Removed: GetServicesByPartIdAsync (ServiceParts dependency dropped)

        private PartResponse MapToPartResponse(Part part, int totalStock = 0)
        {
            return new PartResponse
            {
                PartId = part.PartId,
                PartNumber = part.PartNumber,
                PartName = part.PartName,
                Brand = part.Brand,
                UnitPrice = part.Price,
                ImageUrl = part.ImageUrl,
                IsActive = part.IsActive,
                CreatedAt = part.CreatedAt,
                Rating = part.Rating,
                TotalStock = totalStock
            };
        }

        private async Task ValidateCreatePartRequestAsync(CreatePartRequest request)
        {
            var errors = new List<string>();

            // Check for duplicate part number
            if (!await _partRepository.IsPartNumberUniqueAsync(request.PartNumber.Trim().ToUpper()))
            {
                errors.Add("Mã phụ tùng này đã tồn tại. Vui lòng chọn mã khác.");
            }

            if (errors.Any())
                throw new ArgumentException(string.Join(" ", errors));
        }
    }
}
