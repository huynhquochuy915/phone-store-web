using System;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using WebsiteQuanLiDienThoaiDiDong.Helpers;
using WebsiteQuanLiDienThoaiDiDong.Models;
using WebsiteQuanLiDienThoaiDiDong.Models.ViewModels;
using WebsiteQuanLiDienThoaiDiDong.Services;

namespace WebsiteQuanLiDienThoaiDiDong.Controllers
{
    [RequireLogin]
    public class DatHangController : Controller
    {
        private readonly QL_DienThoaiEntities db = new QL_DienThoaiEntities();
        private readonly CartService cart;
        public DatHangController() { cart = new CartService(db); }

        // Bước xác nhận: nhập thông tin + chọn thanh toán + mã khuyến mãi
        public ActionResult Index()
        {
            // vừa bấm "Mua ngay" (kể cả phải đăng nhập giữa chừng): chỉ tick đúng món đó
            var muaNgay = Session["MuaNgayBienThe"] as int?;
            if (muaNgay.HasValue)
            {
                Session.Remove("MuaNgayBienThe");
                cart.ChiChonBienThe(muaNgay.Value);
            }
            var gio = cart.GetCartVM().GanTrangThaiChon(db, true);
            if (gio.Items.Count == 0) return RedirectToAction("Index", "GioHang");
            if (gio.CoLoi) { TempData["Err"] = "Có sản phẩm vượt quá số lượng tồn kho, vui lòng chỉnh lại giỏ hàng"; return RedirectToAction("Index", "GioHang"); }

            int uid = AuthHelper.UserId.Value;
            var user = db.NguoiDungs.Find(uid);
            var dc = db.DiaChiGiaoHangs.FirstOrDefault(d => d.NguoiDungId == uid && d.MacDinh);
            var vm = new CheckoutVM
            {
                TenNguoiNhan = dc != null ? dc.TenNguoiNhan : user.HoTen,
                SoDienThoai = dc != null ? dc.SoDienThoai : user.SoDienThoai,
                Email = user.Email,
                TinhThanh = dc != null ? dc.TinhThanh : null,
                DiaChiGiao = dc == null ? null : string.Join(", ",
                    new[] { dc.DiaChiChiTiet, dc.PhuongXa, dc.QuanHuyen }.Where(s => !string.IsNullOrWhiteSpace(s)))
            };
             Nap(vm, gio);
            return View(vm);
        }

        // Lưu đơn: gọi sp_DatHang (trừ tồn kho, áp mã, tạo đơn, timeline trong 1 transaction)
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Index(CheckoutVM vm)
        {
            var gio = cart.GetCartVM().GanTrangThaiChon(db, true);
            if (gio.Items.Count == 0) return RedirectToAction("Index", "GioHang");
            if (vm.PhuongThucThanhToan != "COD" && vm.PhuongThucThanhToan != "QR")
                ModelState.AddModelError("PhuongThucThanhToan", "Vui lòng chọn phương thức thanh toán");
            if (!ModelState.IsValid) { Nap(vm, gio); return View(vm); }

            try
            {
                var ma = string.IsNullOrWhiteSpace(vm.MaKhuyenMai) ? null : vm.MaKhuyenMai.Trim();
                // tạo đơn và cộng ưu đãi hạng trong cùng một transaction: lỗi ở đâu cũng hủy toàn bộ
                KetQuaDatHang kq;
                using (var tx = db.Database.BeginTransaction())
                {
                kq = db.Database.SqlQuery<KetQuaDatHang>(
                    "EXEC sp_DatHang @NguoiDungId, @TenNguoiNhan, @SoDienThoai, @Email, @DiaChiGiao, @TinhThanh, @PhuongThucThanhToan, @MaKhuyenMai, @GhiChu",
                    new SqlParameter("@NguoiDungId", AuthHelper.UserId.Value),
                    new SqlParameter("@TenNguoiNhan", vm.TenNguoiNhan),
                    new SqlParameter("@SoDienThoai", vm.SoDienThoai),
                    new SqlParameter("@Email", vm.Email),
                    new SqlParameter("@DiaChiGiao", vm.DiaChiGiao),
                    new SqlParameter("@TinhThanh", vm.TinhThanh),
                    new SqlParameter("@PhuongThucThanhToan", vm.PhuongThucThanhToan),
                    new SqlParameter("@MaKhuyenMai", (object)ma ?? DBNull.Value),
                    new SqlParameter("@GhiChu", (object)vm.GhiChu ?? DBNull.Value)
                ).ToList().Single();
                ApDungUuDaiHang(kq.DonHangId);
                tx.Commit();
                }
                GuiMailXacNhan(kq.DonHangId);
                if (vm.PhuongThucThanhToan == "QR")
                    return RedirectToAction("Pay", "VnPay", new { id = kq.DonHangId });   // sang trang VNPay
                return RedirectToAction("ThanhCong", new { id = kq.DonHangId });
            }
            catch (Exception ex)
            {
                // lỗi nghiệp vụ trong sp_DatHang dùng THROW 5000x nên hiển thị được thẳng cho khách
                var sql = ex as SqlException ?? ex.InnerException as SqlException;
                ModelState.AddModelError("", sql != null && sql.Number >= 50000 ? sql.Message : "Đặt hàng thất bại, vui lòng thử lại");
                Nap(vm, cart.GetCartVM().GanTrangThaiChon(db, true));
                return View(vm);
            }
        }

        public ActionResult ThanhCong(int id)
        {
            int uid = AuthHelper.UserId.Value;
            var dh = db.DonHangs.Include("ChiTietDonHangs").FirstOrDefault(d => d.Id == id && d.NguoiDungId == uid);
            if (dh == null) return HttpNotFound();

            decimal tong = dh.TongTienHang + dh.PhiShip - dh.TienGiam;
            ViewBag.Tong = tong;
            if (dh.PhuongThucThanhToan == "QR" && dh.TrangThaiThanhToan == "ChuaThanhToan" && dh.TrangThai == "ChoXacNhan")
            {
                ViewBag.ChoVnPay = true;
                int phut = int.Parse(CauHinh.Get("QR_HetHan_Phut", "30"));
                ViewBag.ConLaiGiay = Math.Max(0, (int)(dh.NgayDat.AddMinutes(phut) - DateTime.Now).TotalSeconds);
            }
            return View(dh);
        }

        // AJAX: tính lại phí ship + tiền giảm khi đổi tỉnh/thành hoặc nhập mã
        [HttpPost]
        public JsonResult TinhTien(string tinhThanh, string maKhuyenMai)
        {
            var gio = cart.GetCartVM().GanTrangThaiChon(db, true);
            decimal phi = TinhPhiShip(tinhThanh);
            bool coMa = !string.IsNullOrWhiteSpace(maKhuyenMai);
            decimal giam = coMa ? TinhGiam(maKhuyenMai, gio.TongTien) : 0;

            int idx = UuDaiHang.ChiSo(UuDaiHang.TichLuy(db, AuthHelper.UserId.Value));
            var ud = UuDaiHang.Tinh(idx, gio.TongTien, phi, giam);

            return Json(new
            {
                phiShip = phi,
                tienGiam = giam,
                giamHang = ud.Tong,
                tong = gio.TongTien + phi - giam - ud.Tong,
                ngayGiao = TinhSoNgay(tinhThanh),
                message = !coMa ? "" : (giam == 0 ? "Mã không hợp lệ hoặc chưa đủ điều kiện" : "Đã áp dụng mã giảm giá")
            });

        }
        private void Nap(CheckoutVM vm, CartVM gio)
        {
            vm.SoNgayGiao = TinhSoNgay(vm.TinhThanh);
            vm.Cart = gio;
            vm.DanhSachTinh = db.PhiVanChuyens.Where(p => p.TinhThanh != "Khác")
                                .OrderBy(p => p.TinhThanh).Select(p => p.TinhThanh).ToList();
            vm.PhiShip = TinhPhiShip(vm.TinhThanh);
            vm.TienGiam = string.IsNullOrWhiteSpace(vm.MaKhuyenMai) ? 0 : TinhGiam(vm.MaKhuyenMai, gio.TongTien);
            int idx = UuDaiHang.ChiSo(UuDaiHang.TichLuy(db, AuthHelper.UserId.Value));
            vm.TenHang = UuDaiHang.Hangs[idx].Ten;
            vm.GiamHang = UuDaiHang.Tinh(idx, gio.TongTien, vm.PhiShip, vm.TienGiam).Tong;
        }
        // cộng ưu đãi hạng thành viên vào đơn vừa tạo (cột TongThanhToan tự tính theo TienGiam)
        private void ApDungUuDaiHang(int donHangId)
        {
            int uid = AuthHelper.UserId.Value;
            var d = db.Database.SqlQuery<TienDon>(
                "SELECT TongTienHang, PhiShip, TienGiam FROM DonHang WHERE Id = @id AND NguoiDungId = @u",
                new SqlParameter("@id", donHangId), new SqlParameter("@u", uid)).Single();

            int idx = UuDaiHang.ChiSo(UuDaiHang.TichLuy(db, uid));
            var ud = UuDaiHang.Tinh(idx, d.TongTienHang, d.PhiShip, d.TienGiam);
            if (ud.Tong <= 0) return;

            db.Database.ExecuteSqlCommand(
                "UPDATE DonHang SET TienGiam = TienGiam + @g WHERE Id = @id AND NguoiDungId = @u",
                new SqlParameter("@g", ud.Tong), new SqlParameter("@id", donHangId), new SqlParameter("@u", uid));
        }

        // gửi email xác nhận; lỗi gửi mail không làm hỏng đơn hàng
        private void GuiMailXacNhan(int donHangId)
        {
            try
            {
                var dh = db.DonHangs.AsNoTracking().First(d => d.Id == donHangId);
                string shop = CauHinh.Get("TenCuaHang", "PhoneStore");
                string tieuDe = "[" + shop + "] Xác nhận đơn hàng " + dh.MaDonHang;
                string body = "<p>Xin chào <b>" + HttpUtility.HtmlEncode(dh.TenNguoiNhan) + "</b>,</p>"
                    + "<p>Cửa hàng đã nhận đơn <b>" + dh.MaDonHang + "</b>. Tổng thanh toán: <b>"
                    + (dh.TongTienHang + dh.PhiShip - dh.TienGiam).ToString("N0") + "đ</b>.</p>"
                    + (dh.PhuongThucThanhToan == "QR" ? "<p>Vui lòng hoàn tất thanh toán qua VNPay để đơn được xử lý.</p>" : "");
                string loi;
                bool ok = EmailHelper.Send(dh.Email, tieuDe, body, out loi);
                if (loi != null && loi.Length > 300) loi = loi.Substring(0, 300);
                db.Database.ExecuteSqlCommand(
                    "INSERT INTO NhatKyEmail (DonHangId, EmailNhan, TieuDe, TrangThai, ThongBaoLoi) VALUES (@d, @e, @t, @s, @l)",
                    new SqlParameter("@d", donHangId), new SqlParameter("@e", dh.Email), new SqlParameter("@t", tieuDe),
                    new SqlParameter("@s", ok ? "ThanhCong" : "ThatBai"), new SqlParameter("@l", (object)loi ?? DBNull.Value));
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        }
        private decimal TinhPhiShip(string tinh)
        {
            var phi = db.PhiVanChuyens.Where(p => p.TinhThanh == tinh).Select(p => (decimal?)p.PhiShip).FirstOrDefault();
            if (phi == null) phi = db.PhiVanChuyens.Where(p => p.TinhThanh == "Khác").Select(p => (decimal?)p.PhiShip).FirstOrDefault();
            return phi ?? 0;
        }
        private int TinhSoNgay(string tinh)
        {
            if (string.IsNullOrEmpty(tinh)) return 0;
            var n = db.PhiVanChuyens.Where(p => p.TinhThanh == tinh).Select(p => (int?)p.SoNgayGiao).FirstOrDefault();
            if (n == null) n = db.PhiVanChuyens.Where(p => p.TinhThanh == "Khác").Select(p => (int?)p.SoNgayGiao).FirstOrDefault();
            return n ?? 0;
        }
        private decimal TinhGiam(string ma, decimal tong)
        {
            return db.Database.SqlQuery<decimal>("SELECT dbo.fn_TinhTienGiam(@p0, @p1)", ma.Trim(), tong).FirstOrDefault();
        }

        protected override void Dispose(bool disposing) { if (disposing) db.Dispose(); base.Dispose(disposing); }
    }
}