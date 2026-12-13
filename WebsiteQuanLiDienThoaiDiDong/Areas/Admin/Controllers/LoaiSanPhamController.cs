using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Web.Mvc;
using WebsiteQuanLiDienThoaiDiDong.Helpers;
using WebsiteQuanLiDienThoaiDiDong.Models;

namespace WebsiteQuanLiDienThoaiDiDong.Areas.Admin.Controllers
{
    public class LoaiSanPhamController : AdminBaseController
    {
        private readonly QL_DienThoaiEntities db = new QL_DienThoaiEntities();

        private bool LaLoaiHeThong(int id)
        {
            int hangCu; int.TryParse(CauHinh.Get("LoaiId_HangCu", "0"), out hangCu);
            return id == 1 || id == 3 || id == hangCu;
        }

        public ActionResult Index(string q)
        {
            var query = db.LoaiSanPhams.AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var tk = q.Trim();
                query = query.Where(x => x.TenLoai.Contains(tk));
            }
            var ds = query.OrderBy(x => x.Id).Select(x => new LoaiDongVM
            {
                Id = x.Id, TenLoai = x.TenLoai, MoTa = x.MoTa, HienThi = x.HienThi,
                SoSanPham = x.SanPhams.Count()
            }).ToList();
            ViewBag.Q = q;
            return View(ds);
        }

        [HttpGet]
        public ActionResult Tao() { return View(new LoaiVM { HienThi = true }); }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Tao(LoaiVM m)
        {
            KiemTraTrung(m);
            if (!ModelState.IsValid) return View(m);
            db.LoaiSanPhams.Add(new LoaiSanPham { TenLoai = m.TenLoai.Trim(), MoTa = m.MoTa, HienThi = m.HienThi });
            db.SaveChanges();
            TempData["Msg"] = "Đã thêm loại \"" + m.TenLoai.Trim() + "\".";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public ActionResult Sua(int id)
        {
            var l = db.LoaiSanPhams.Find(id);
            if (l == null) return HttpNotFound();
            return View(new LoaiVM { Id = l.Id, TenLoai = l.TenLoai, MoTa = l.MoTa, HienThi = l.HienThi });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Sua(LoaiVM m)
        {
            var l = db.LoaiSanPhams.Find(m.Id);
            if (l == null) return HttpNotFound();
            KiemTraTrung(m);
            if (!ModelState.IsValid) return View(m);
            l.TenLoai = m.TenLoai.Trim();
            l.MoTa = m.MoTa;
            l.HienThi = m.HienThi;
            db.SaveChanges();
            TempData["Msg"] = "Đã cập nhật loại \"" + l.TenLoai + "\".";
            return RedirectToAction("Index");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult DoiTrangThai(int id)
        {
            var l = db.LoaiSanPhams.Find(id);
            if (l == null) return HttpNotFound();
            l.HienThi = !l.HienThi;
            db.SaveChanges();
            TempData["Msg"] = (l.HienThi ? "Đã hiện loại " : "Đã ẩn loại ") + l.TenLoai + " (menu cập nhật theo).";
            return RedirectToAction("Index");
        }

        [HttpPost, ValidateAntiForgeryToken, WebsiteQuanLiDienThoaiDiDong.Helpers.RequireRole("Admin")]
        public ActionResult Xoa(int id)
        {
            var l = db.LoaiSanPhams.Find(id);
            if (l == null) return HttpNotFound();

            if (LaLoaiHeThong(id))
            {
                TempData["Err"] = "\"" + l.TenLoai + "\" là loại hệ thống (menu đang dùng) nên không xóa được. Bạn có thể ẩn nó.";
                return RedirectToAction("Index");
            }
            int n = db.SanPhams.Count(s => s.LoaiId == id);
            if (n > 0)
            {
                TempData["Err"] = "Loại \"" + l.TenLoai + "\" đang có " + n + " sản phẩm. Hãy chuyển sản phẩm sang loại khác hoặc chọn Ẩn.";
                return RedirectToAction("Index");
            }
            db.LoaiSanPhams.Remove(l);
            db.SaveChanges();
            TempData["Msg"] = "Đã xóa loại \"" + l.TenLoai + "\".";
            return RedirectToAction("Index");
        }

        private void KiemTraTrung(LoaiVM m)
        {
            var ten = (m.TenLoai ?? "").Trim();
            if (ten != "" && db.LoaiSanPhams.Any(x => x.TenLoai == ten && x.Id != m.Id))
                ModelState.AddModelError("TenLoai", "Tên loại này đã tồn tại.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }

    public class LoaiVM
    {
        public int Id { get; set; }
        [Required(ErrorMessage = "Nhập tên loại"), StringLength(100)] public string TenLoai { get; set; }
        [StringLength(300)] public string MoTa { get; set; }
        public bool HienThi { get; set; }
    }

    public class LoaiDongVM
    {
        public int Id { get; set; }
        public string TenLoai { get; set; }
        public string MoTa { get; set; }
        public bool HienThi { get; set; }
        public int SoSanPham { get; set; }
    }
}
