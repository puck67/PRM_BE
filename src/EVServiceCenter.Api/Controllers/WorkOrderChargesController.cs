using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using EVServiceCenter.Application.Configurations;
using EVServiceCenter.Domain.Entities;
using EVServiceCenter.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace EVServiceCenter.Api.Controllers
{
[ApiController]
[Route("api/bookings/{bookingId:int}/charges")]
[Authorize]
public class WorkOrderChargesController : ControllerBase
    {
        private readonly IBookingRepository _bookingRepo;
        private readonly IInvoiceRepository _invoiceRepo;
        private readonly IPaymentRepository _paymentRepo;
        private readonly IWorkOrderPartRepository _workOrderPartRepo;
        private readonly ICustomerServiceCreditRepository _customerServiceCreditRepo;
        private readonly IMaintenanceChecklistRepository _checklistRepo;
        private readonly HttpClient _httpClient;
        private readonly EVServiceCenter.Application.Interfaces.IEmailService _email;
        private readonly PayOsOptions _payos;
        private readonly ILogger<WorkOrderChargesController> _logger;

        public WorkOrderChargesController(
            IBookingRepository bookingRepo,
            IInvoiceRepository invoiceRepo,
            IPaymentRepository paymentRepo,
            IWorkOrderPartRepository workOrderPartRepo,
            ICustomerServiceCreditRepository customerServiceCreditRepo,
            IMaintenanceChecklistRepository checklistRepo,
            IOptions<PayOsOptions> payos,
            HttpClient httpClient,
            EVServiceCenter.Application.Interfaces.IEmailService email,
            ILogger<WorkOrderChargesController> logger)
        {
            _bookingRepo = bookingRepo;
            _invoiceRepo = invoiceRepo;
            _paymentRepo = paymentRepo;
            _workOrderPartRepo = workOrderPartRepo;
            _customerServiceCreditRepo = customerServiceCreditRepo;
            _checklistRepo = checklistRepo;
            _httpClient = httpClient;
            _payos = payos.Value;
            _email = email;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetCharges(int bookingId)
        {
            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });

            // Tính serviceFee từ booking.Service.BasePrice
            var serviceFee = booking.Service?.BasePrice ?? 0m;
            
            // Tính discount nếu dùng gói
            decimal discount = 0m;
            if (booking.AppliedCreditId.HasValue)
            {
                var appliedCredit = await _customerServiceCreditRepo.GetByIdAsync(booking.AppliedCreditId.Value);
                if (appliedCredit?.ServicePackage != null)
                {
                    discount = serviceFee * ((appliedCredit.ServicePackage.DiscountPercent ?? 0) / 100);
                }
            }

            // Tính parts từ WorkOrderParts (đã thay thực tế)
            var workOrderParts = await _workOrderPartRepo.GetByBookingIdAsync(bookingId);
            
            // Tính parts từ Checklist FAIL (cần thay)
            var checklist = await _checklistRepo.GetByBookingIdAsync(bookingId);
            var failedChecklistParts = checklist?.MaintenanceChecklistResults?.
                Where(r => r.Result == "FAIL" && r.PartId.HasValue && r.Part != null)
                .ToList() ?? new List<MaintenanceChecklistResult>();
            
            // Merge items từ cả 2 nguồn
            var items = new List<object>();
            
            // Add WorkOrderParts
            foreach (var p in workOrderParts)
            {
                items.Add(new {
                    partId = p.PartId,
                    partName = p.Part?.PartName ?? "Unknown",
                    partNumber = p.Part?.PartNumber ?? "",
                    quantity = p.QuantityUsed,
                    unitPrice = p.Part?.Price ?? 0,
                    subtotal = p.QuantityUsed * (p.Part?.Price ?? 0),
                    source = "workorder"
                });
            }
            
            // Add Failed checklist parts (nếu chưa có trong WorkOrderParts)
            var workOrderPartIds = workOrderParts.Select(p => p.PartId).ToHashSet();
            foreach (var r in failedChecklistParts)
            {
                if (!workOrderPartIds.Contains(r.PartId!.Value))
                {
                    items.Add(new {
                        partId = r.PartId!.Value,
                        partName = r.Part?.PartName ?? "Unknown",
                        partNumber = r.Part?.PartNumber ?? "",
                        quantity = 1,
                        unitPrice = r.Part?.Price ?? 0,
                        subtotal = r.Part?.Price ?? 0,
                        source = "checklist"
                    });
                }
            }
            
            var subtotalParts = workOrderParts.Sum(p => p.QuantityUsed * (p.Part?.Price ?? 0))
                + failedChecklistParts.Where(r => r.PartId.HasValue && !workOrderPartIds.Contains(r.PartId.Value))
                    .Sum(r => r.Part?.Price ?? 0);
            
            var total = serviceFee - discount + subtotalParts;
            
            return Ok(new { bookingId, subtotalParts, serviceFee, discount, tax = 0m, total, items });
        }

        [HttpGet("/api/bookings/{bookingId:int}/invoice")]
        public async Task<IActionResult> GetInvoice(int bookingId)
        {
            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });
            // Dùng bookingId để lấy invoice gần nhất cho booking này
            var invoice = await _invoiceRepo.GetByBookingIdAsync(bookingId);
            if (invoice == null) return NotFound(new { success = false, message = "Chưa có hóa đơn cho booking" });
            return Ok(new { success = true, data = new { invoice.InvoiceId, invoice.Status, invoice.CreatedAt } });
        }

        [HttpGet("/api/bookings/{bookingId:int}/payments")]
        public async Task<IActionResult> GetPayments(int bookingId)
        {
            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });
            var invoice = await _invoiceRepo.GetByBookingIdAsync(bookingId);
            if (invoice == null) return NotFound(new { success = false, message = "Chưa có hóa đơn cho booking" });
            var list = await _paymentRepo.GetByInvoiceIdAsync(invoice.InvoiceId, null, null, null, null);
            var resp = list.Select(p => new { p.PaymentId, p.PaymentCode, p.PaymentMethod, p.Amount, p.Status, p.PaidAt, p.CreatedAt });
            return Ok(new { success = true, data = resp });
        }


        [HttpPost("link")]
        public async Task<IActionResult> CreatePaymentLink(int bookingId)
        {
            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });

            // Tính tổng tiền theo logic: serviceFee + parts - discount
            var serviceFee = booking.Service?.BasePrice ?? 0m;
            
            // Tính discount nếu dùng gói
            decimal discount = 0m;
            if (booking.AppliedCreditId.HasValue)
            {
                var appliedCredit = await _customerServiceCreditRepo.GetByIdAsync(booking.AppliedCreditId.Value);
                if (appliedCredit?.ServicePackage != null)
                {
                    discount = serviceFee * ((appliedCredit.ServicePackage.DiscountPercent ?? 0) / 100);
                }
            }
            
            // Tính parts từ WorkOrderParts (đã thay thực tế)
            var workOrderParts = await _workOrderPartRepo.GetByBookingIdAsync(bookingId);
            
            // Tính parts từ Checklist FAIL (cần thay)
            var checklist = await _checklistRepo.GetByBookingIdAsync(bookingId);
            var failedChecklistParts = checklist?.MaintenanceChecklistResults?.
                Where(r => r.Result == "FAIL" && r.PartId.HasValue && r.Part != null)
                .ToList() ?? new List<MaintenanceChecklistResult>();
            
            var workOrderPartIds = workOrderParts.Select(p => p.PartId).ToHashSet();
            var partsAmount = workOrderParts.Sum(p => p.QuantityUsed * (p.Part?.Price ?? 0))
                + failedChecklistParts.Where(r => r.PartId.HasValue && !workOrderPartIds.Contains(r.PartId.Value))
                    .Sum(r => r.Part?.Price ?? 0);
            
            var total = serviceFee - discount + partsAmount;
            _logger.LogInformation("Payment link calculation for booking {BookingId}: serviceFee={ServiceFee}, discount={Discount}, parts={Parts}, total={Total}", 
                bookingId, serviceFee, discount, partsAmount, total);
            
            if (total <= 0) return BadRequest(new { success = false, message = "Tổng tiền phải lớn hơn 0", debug = new { serviceFee, discount, partsAmount, total } });

            // Tạo orderCode unique bằng timestamp (lấy 6 số cuối của Unix timestamp)
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var uniqueSuffix = timestamp % 1000000; // 6 chữ số cuối
            var orderCode = long.Parse($"{bookingId}{uniqueSuffix}");
            var amount = (int)Math.Round((decimal)total);
            var description = ($"BOOKING-{bookingId}-Charges").Substring(0, Math.Min(25, $"BOOKING-{bookingId}-Charges".Length));
            var returnUrl = _payos.ReturnUrl ?? string.Empty;
            var cancelUrl = _payos.CancelUrl ?? string.Empty;
            
            // Tạo canonical string và signature giống PaymentService
            var canonical = string.Create(System.Globalization.CultureInfo.InvariantCulture, 
                $"amount={amount}&cancelUrl={cancelUrl}&description={description}&orderCode={orderCode}&returnUrl={returnUrl}");
            var signature = ComputeHmacSha256Hex(canonical, _payos.ChecksumKey);
            
            var payload = new
            {
                orderCode,
                amount,
                description,
                items = new List<object>(), // No parts available yet
                returnUrl,
                cancelUrl,
                signature
            };

            var url = $"{_payos.BaseUrl.TrimEnd('/')}/v2/payment-requests";
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url));
            request.Headers.Add("x-client-id", _payos.ClientId);
            request.Headers.Add("x-api-key", _payos.ApiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request);
            var responseText = await response.Content.ReadAsStringAsync();
            
            _logger.LogInformation("PayOS Response Status: {StatusCode}", response.StatusCode);
            _logger.LogInformation("PayOS Response Body: {ResponseText}", responseText);
            
            var json = JsonDocument.Parse(responseText).RootElement;
            
            // Check PayOS response code
            var payosCode = json.TryGetProperty("code", out var codeElem) ? codeElem.GetString() : null;
            var payosDesc = json.TryGetProperty("desc", out var descElem) ? descElem.GetString() : null;
            
            if (payosCode != "00")
            {
                _logger.LogWarning("PayOS error - code: {Code}, desc: {Desc}", payosCode, payosDesc);
                return BadRequest(new { 
                    success = false, 
                    message = $"PayOS error: {payosDesc ?? "Unknown error"}", 
                    code = payosCode,
                    response = responseText 
                });
            }
            
            // PayOS response format: { "code": "00", "data": { "checkoutUrl": "...", "qrCode": "..." } }
            if (json.TryGetProperty("data", out var dataElem) && dataElem.ValueKind == JsonValueKind.Object)
            {
                var checkoutUrl = dataElem.TryGetProperty("checkoutUrl", out var urlElem) ? urlElem.GetString() : null;
                var qrCode = dataElem.TryGetProperty("qrCode", out var qrElem) ? qrElem.GetString() : null;
                
                if (!string.IsNullOrEmpty(checkoutUrl))
                {
                    _logger.LogInformation("PayOS success - checkoutUrl: {Url}, qrCode length: {Length}", 
                        checkoutUrl, qrCode?.Length ?? 0);
                    return Ok(new { 
                        success = true,
                        checkoutUrl, 
                        qrCode,
                        orderCode,
                        amount = (double)total
                    });
                }
            }
            
            _logger.LogWarning("Cannot find checkoutUrl in PayOS response");
            return BadRequest(new { success = false, message = "Không tìm thấy checkoutUrl trong response PayOS", response = responseText });
        }

        private static string ComputeHmacSha256Hex(string data, string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(key));
            var hashBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
            var sb = new StringBuilder(hashBytes.Length * 2);
            for (int i = 0; i < hashBytes.Length; i++) sb.Append(hashBytes[i].ToString("x2"));
            return sb.ToString();
        }

        [HttpPost("confirm")]
        public async Task<IActionResult> Confirm(int bookingId, [FromQuery] long orderCode)
        {
            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });

            var getUrl = $"{_payos.BaseUrl.TrimEnd('/')}/payment-requests/{orderCode}";
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(getUrl));
            request.Headers.Add("x-client-id", _payos.ClientId);
            request.Headers.Add("x-api-key", _payos.ApiKey);
            var resp = await _httpClient.SendAsync(request);
            
            // Handle 404 - payment not found yet (user hasn't paid)
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return BadRequest(new { success = false, message = "Chưa thanh toán hoặc orderCode không tồn tại" });
            }
            
            // Handle other errors
            if (!resp.IsSuccessStatusCode)
            {
                var errorBody = await resp.Content.ReadAsStringAsync();
                _logger.LogWarning("PayOS API error: {StatusCode} - {Body}", resp.StatusCode, errorBody);
                return BadRequest(new { success = false, message = $"Lỗi PayOS: {resp.StatusCode}" });
            }
            
            var data = await resp.Content.ReadFromJsonAsync<JsonElement>();
            var status = data.GetProperty("data").GetProperty("status").GetString();
            if (status != "PAID" && status != "SUCCESS" && status != "COMPLETED")
                return BadRequest(new { success = false, message = $"Trạng thái PayOS: {status}" });

            // WorkOrder functionality merged into Booking - no separate work order needed
            var total = 0m; // No parts available yet
            var invoice = new Domain.Entities.Invoice
            {
                BookingId = bookingId,
                CustomerId = booking.CustomerId,
                Email = booking.Customer?.User?.Email,
                Phone = booking.Customer?.User?.PhoneNumber,
                Status = "PAID",
                CreatedAt = DateTime.UtcNow,
                
            };
            invoice = await _invoiceRepo.CreateMinimalAsync(invoice);


            var payment = (Domain.Entities.Payment?)null;
            if (payment == null)
            {
                payment = new Domain.Entities.Payment
                {
                    PaymentCode = $"PAY{DateTime.UtcNow:yyyyMMddHHmmss}{bookingId}",
                    InvoiceId = invoice.InvoiceId,
                    PaymentMethod = "PAYOS",
                    Amount = (int)Math.Round((decimal)total),
                    Status = "PAID",
                    PaidAt = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow,
                };
                await _paymentRepo.CreateAsync(payment);
            }
            else
            {
                payment.InvoiceId = invoice.InvoiceId;
                payment.Status = "PAID";
                payment.PaidAt = DateTime.UtcNow;
                await _paymentRepo.UpdateAsync(payment);
            }

            try
            {
                var customerEmail = booking.Customer?.User?.Email;
                if (!string.IsNullOrWhiteSpace(customerEmail))
                {
                    var pdf = BuildInvoicePdf(invoice);
                    var subject = $"Hóa đơn phát sinh #{invoice.InvoiceId}";
                    var body = $"<p>Cảm ơn bạn đã thanh toán phát sinh.</p><p>Mã hóa đơn: {invoice.InvoiceId}</p>";
                    await _email.SendEmailWithAttachmentAsync(customerEmail, subject, body, $"Invoice_{invoice.InvoiceId}.pdf", pdf);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Send invoice email failed: {Error}", ex.Message);
            }

            return Ok(new { success = true, invoiceId = invoice.InvoiceId, status = "PAID" });
        }

        public class OfflinePaymentRequest
        {
            public int Amount { get; set; }
            public int PaidByUserId { get; set; }
            public string Note { get; set; } = string.Empty;
        }

        [HttpPost("offline")]
        public async Task<IActionResult> CreateOffline(int bookingId, [FromBody] OfflinePaymentRequest req)
        {
            if (req == null || req.Amount <= 0 || req.PaidByUserId <= 0)
                return BadRequest(new { success = false, message = "amount và paidByUserId là bắt buộc" });

            var booking = await _bookingRepo.GetBookingByIdAsync(bookingId);
            if (booking == null) return NotFound(new { success = false, message = "Booking không tồn tại" });

            // WorkOrder functionality merged into Booking - no separate work order needed
            var total = req.Amount; // Use provided amount

            // Tạo invoice DETAIL
            var invoice = new Domain.Entities.Invoice
            {
                BookingId = bookingId,
                CustomerId = booking.CustomerId,
                Email = booking.Customer?.User?.Email,
                Phone = booking.Customer?.User?.PhoneNumber,
                Status = "PAID",
                CreatedAt = DateTime.UtcNow,
                
            };
            invoice = await _invoiceRepo.CreateMinimalAsync(invoice);

            var payment = new Domain.Entities.Payment
            {
                PaymentCode = $"PAYCASH{DateTime.UtcNow:yyyyMMddHHmmss}{bookingId}",
                InvoiceId = invoice.InvoiceId,
                PaymentMethod = "CASH",
                Amount = (int)Math.Round((decimal)total),
                Status = "PAID",
                PaidAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                PaidByUserID = req.PaidByUserId,
            };
            await _paymentRepo.CreateAsync(payment);

            return Ok(new { success = true, invoiceId = invoice.InvoiceId, paymentId = payment.PaymentId, status = payment.Status });
        }

        private static byte[] BuildInvoicePdf(Domain.Entities.Invoice invoice)
        {
            // Simple PDF using plain text (placeholder). Replace with QuestPDF if available.
            var sb = new StringBuilder();
            sb.AppendLine($"Invoice: {invoice.InvoiceId}");
            sb.AppendLine($"Date: {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"Customer email: {invoice.Email}");
            sb.AppendLine("Items: (chi tiết đã giản lược)");
            return Encoding.UTF8.GetBytes(sb.ToString());
        }
    }
}


