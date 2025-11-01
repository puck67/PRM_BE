using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using EVServiceCenter.Application.Interfaces;
using EVServiceCenter.Application.Models.Requests;
using EVServiceCenter.Application.Models.Responses;
using System;
using System.Linq;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace EVServiceCenter.WebAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Policy = "AuthenticatedUser")] // Tất cả user đã đăng nhập
    public class VehicleController : ControllerBase
    {
        private readonly IVehicleService _vehicleService;
        private readonly EVServiceCenter.Domain.Interfaces.IVehicleRepository _vehicleRepository;
        private readonly EVServiceCenter.Domain.Interfaces.ICustomerRepository _customerRepository;
        private readonly ILogger<VehicleController> _logger;
        // WorkOrderRepository removed - functionality merged into BookingRepository
        

        public VehicleController(IVehicleService vehicleService, EVServiceCenter.Domain.Interfaces.IVehicleRepository vehicleRepository, EVServiceCenter.Domain.Interfaces.ICustomerRepository customerRepository, ILogger<VehicleController> logger)
        {
            _vehicleService = vehicleService;
            _vehicleRepository = vehicleRepository;
            _customerRepository = customerRepository;
            _logger = logger;
            // WorkOrderRepository removed - functionality merged into BookingRepository
        }

        /// <summary>
        /// Lấy danh sách xe với phân trang và tìm kiếm
        /// </summary>
        /// <param name="pageNumber">Số trang (mặc định: 1)</param>
        /// <param name="pageSize">Kích thước trang (mặc định: 10)</param>
        /// <param name="customerId">Lọc theo khách hàng (chỉ Admin/Manager được dùng)</param>
        /// <param name="searchTerm">Từ khóa tìm kiếm</param>
        /// <returns>Danh sách xe</returns>
        [HttpGet]
        public async Task<IActionResult> GetVehicles(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] int? customerId = null,
            [FromQuery] string? searchTerm = null)
        {
            try
            {
                // Validate pagination parameters
                if (pageNumber < 1) pageNumber = 1;
                if (pageSize < 1 || pageSize > 100) pageSize = 10;

                // Check user role and apply appropriate filtering
                var isAdmin = User.IsInRole("ADMIN") || User.IsInRole("MANAGER");
                var isCustomer = User.IsInRole("CUSTOMER");

                if (isCustomer)
                {
                    // Customer can only see their own vehicles
                    var userIdClaim = User.Claims.FirstOrDefault(c => 
                        c.Type == ClaimTypes.NameIdentifier || 
                        c.Type == "userId" || 
                        c.Type == "sub");
                    if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out var userId))
                    {
                        return Unauthorized(new { success = false, message = "Không thể xác định thông tin người dùng" });
                    }

                    // Get customer ID from user ID
                    var customer = await _customerRepository.GetCustomerByUserIdAsync(userId);
                    if (customer == null)
                    {
                        return NotFound(new { success = false, message = "Không tìm thấy thông tin khách hàng" });
                    }

                    // Force customerId to be the current customer's ID
                    customerId = customer.CustomerId;
                }
                else if (!isAdmin)
                {
                    // Only Admin/Manager can access this endpoint without restrictions
                    return Forbid();
                }

                var result = await _vehicleService.GetVehiclesAsync(pageNumber, pageSize, customerId, searchTerm);
                
                return Ok(new { 
                    success = true, 
                    message = "Lấy danh sách xe thành công",
                    data = result
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

        public class UpdateMileageRequest { public int CurrentMileage { get; set; } }

        [HttpPost("{vehicleId:int}/mileage")]
        public async Task<IActionResult> UpdateMileage(int vehicleId, [FromBody] UpdateMileageRequest req)
        {
            try
            {
                if (req == null || req.CurrentMileage < 0)
                    return BadRequest(new { success = false, message = "CurrentMileage không hợp lệ" });
                var v = await _vehicleRepository.GetVehicleByIdAsync(vehicleId);
                if (v == null) return NotFound(new { success = false, message = "Không tìm thấy xe" });
                v.CurrentMileage = req.CurrentMileage;
                await _vehicleRepository.UpdateVehicleAsync(v);
                return Ok(new { success = true, vehicleId, currentMileage = v.CurrentMileage });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpGet("{vehicleId:int}/next-service-due")]
        public async Task<IActionResult> GetNextServiceDue(int vehicleId, [FromQuery] int? serviceId = null)
        {
            try
            {
                var vehicle = await _vehicleRepository.GetVehicleByIdAsync(vehicleId);
                if (vehicle == null) return NotFound(new { success = false, message = "Không tìm thấy xe" });

                DateTime? lastDate = vehicle.LastServiceDate?.ToDateTime(TimeOnly.MinValue);
                int? lastMileage = vehicle.CurrentMileage;
                int? effectiveServiceId = serviceId;

                // WorkOrder functionality merged into Booking - get last completed booking instead
                // This would need to be implemented in BookingRepository if needed
                // For now, using vehicle's own data

                if (!effectiveServiceId.HasValue)
                {
                    return Ok(new { success = true, message = "Chưa xác định được dịch vụ để tính chu kỳ", data = new { vehicleId, next = (object?)null } });
                }

                // Policy feature removed
                if (true)
                {
                    return Ok(new { success = true, message = "Chưa cấu hình chính sách bảo trì (đã loại bỏ)", data = new { vehicleId, serviceId = effectiveServiceId } });
                }
                
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        /// <summary>
        /// Lấy thông tin xe theo ID
        /// </summary>
        /// <param name="id">ID xe</param>
        /// <returns>Thông tin xe</returns>
        [HttpGet("{id}")]
        public async Task<IActionResult> GetVehicleById(int id)
        {
            try
            {
                if (id <= 0)
                    return BadRequest(new { success = false, message = "ID xe không hợp lệ" });

                var vehicle = await _vehicleService.GetVehicleByIdAsync(id);
                
                return Ok(new { 
                    success = true, 
                    message = "Lấy thông tin xe thành công",
                    data = vehicle
                });
            }
            catch (ArgumentException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

        /// <summary>
        /// Kiểm tra customer có tồn tại không
        /// </summary>
        /// <param name="customerId">ID của customer</param>
        /// <returns>Thông tin customer</returns>
        [HttpGet("check-customer/{customerId}")]
        public async Task<IActionResult> CheckCustomerExists(int customerId)
        {
            try
            {
                _logger.LogInformation($"Checking customer existence for ID: {customerId}");
                
                // Kiểm tra customer với và không có User
                var customer = await _customerRepository.GetCustomerByIdAsync(customerId);
                var customerDebug = await _customerRepository.GetCustomerByIdDebugAsync(customerId);
                
                if (customerDebug == null)
                {
                    return NotFound(new { 
                        success = false, 
                        message = "Khách hàng không tồn tại",
                        customerId = customerId
                    });
                }

                if (customer == null)
                {
                    return Ok(new {
                        success = true,
                        message = "Khách hàng tồn tại nhưng thiếu thông tin User",
                        data = new {
                            customerId = customerDebug.CustomerId,
                            userId = customerDebug.UserId,
                            isGuest = customerDebug.IsGuest,
                            userExists = false,
                            fullName = "N/A",
                            email = "N/A",
                            phoneNumber = "N/A"
                        }
                    });
                }

                return Ok(new {
                    success = true,
                    message = "Khách hàng tồn tại và có đầy đủ thông tin",
                    data = new {
                        customerId = customer.CustomerId,
                        userId = customer.UserId,
                        isGuest = customer.IsGuest,
                        userExists = true,
                        fullName = customer.User?.FullName,
                        email = customer.User?.Email,
                        phoneNumber = customer.User?.PhoneNumber
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error checking customer existence for ID: {customerId}");
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống khi kiểm tra khách hàng" 
                });
            }
        }

        /// <summary>
        /// Tạo xe mới
        /// </summary>
        /// <param name="request">Thông tin xe mới</param>
        /// <returns>Thông tin xe đã tạo</returns>
        [HttpPost]
        public async Task<IActionResult> CreateVehicle([FromBody] CreateVehicleRequest request)
        {
            try
            {
                // Debug logging
                _logger.LogInformation($"CreateVehicle request received: CustomerId={request?.CustomerId}, VIN={request?.Vin}, LicensePlate={request?.LicensePlate}");

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    _logger.LogWarning($"ModelState validation failed: {string.Join(", ", errors)}");
                    return BadRequest(new { 
                        success = false, 
                        message = "Dữ liệu không hợp lệ", 
                        errors = errors 
                    });
                }

                var vehicle = await _vehicleService.CreateVehicleAsync(request!);
                
                return CreatedAtAction(nameof(GetVehicleById), new { id = vehicle.VehicleId }, new { 
                    success = true, 
                    message = "Tạo xe thành công",
                    data = vehicle
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

        /// <summary>
        /// Cập nhật thông tin xe
        /// </summary>
        /// <param name="id">ID xe</param>
        /// <param name="request">Thông tin cập nhật</param>
        /// <returns>Kết quả cập nhật</returns>
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateVehicle(int id, [FromBody] UpdateVehicleRequest request)
        {
            try
            {
                if (id <= 0)
                    return BadRequest(new { success = false, message = "ID xe không hợp lệ" });

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    return BadRequest(new { 
                        success = false, 
                        message = "Dữ liệu không hợp lệ", 
                        errors = errors 
                    });
                }

                var vehicle = await _vehicleService.UpdateVehicleAsync(id, request);
                
                return Ok(new { 
                    success = true, 
                    message = "Cập nhật xe thành công",
                    data = vehicle
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

        /// <summary>
        /// Lấy thông tin khách hàng theo ID xe
        /// </summary>
        /// <param name="id">ID xe</param>
        /// <returns>Thông tin khách hàng</returns>
        [HttpGet("{id}/customer")]
        public async Task<IActionResult> GetCustomerByVehicleId(int id)
        {
            try
            {
                if (id <= 0)
                    return BadRequest(new { success = false, message = "ID xe không hợp lệ" });

                var customer = await _vehicleService.GetCustomerByVehicleIdAsync(id);
                
                return Ok(new { 
                    success = true, 
                    message = "Lấy thông tin khách hàng thành công",
                    data = customer
                });
            }
            catch (ArgumentException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }


        /// <summary>
        /// Debug endpoint để kiểm tra dữ liệu vehicle và customer
        /// </summary>
        /// <param name="vehicleId">ID xe</param>
        /// <returns>Thông tin debug</returns>
        [HttpGet("{vehicleId:int}/debug")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DebugVehicleData(int vehicleId)
        {
            try
            {
                var vehicle = await _vehicleRepository.GetVehicleByIdAsync(vehicleId);
                if (vehicle == null)
                    return NotFound(new { success = false, message = "Không tìm thấy xe" });

                var customer = await _customerRepository.GetCustomerByIdAsync(vehicle.CustomerId);
                
                return Ok(new { 
                    success = true, 
                    data = new {
                        vehicleId = vehicle.VehicleId,
                        vehicleCustomerId = vehicle.CustomerId,
                        customerId = customer?.CustomerId,
                        customerUserId = customer?.UserId,
                        customerName = customer?.User?.FullName,
                        customerEmail = customer?.User?.Email,
                        customerPhone = customer?.User?.PhoneNumber,
                        vehicleVin = vehicle.Vin,
                        vehicleLicensePlate = vehicle.LicensePlate
                    }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

        /// <summary>
        /// Tìm xe theo VIN hoặc biển số xe
        /// </summary>
        /// <param name="vinOrLicensePlate">VIN hoặc biển số xe</param>
        /// <returns>Thông tin xe</returns>
        [HttpGet("search/{vinOrLicensePlate}")]
        public async Task<IActionResult> GetVehicleByVinOrLicensePlate(string vinOrLicensePlate)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(vinOrLicensePlate))
                    return BadRequest(new { success = false, message = "VIN hoặc biển số xe không được để trống" });

                var vehicle = await _vehicleService.GetVehicleByVinOrLicensePlateAsync(vinOrLicensePlate);
                
                return Ok(new { 
                    success = true, 
                    message = "Tìm xe thành công",
                    data = vehicle
                });
            }
            catch (ArgumentException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    success = false, 
                    message = "Lỗi hệ thống: " + ex.Message 
                });
            }
        }

    }
}
