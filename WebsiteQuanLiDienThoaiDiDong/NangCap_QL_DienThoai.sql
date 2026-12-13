-- =====================================================================
--  NÂNG CẤP NGHIỆP VỤ ĐƠN HÀNG (chạy lại nhiều lần cũng không sao)
--  Database đang dùng: chỉ cần chạy file này một lần trong SSMS (F5).
--  Cài mới: QL_DienThoai.sql đã gồm sẵn phần này ở cuối file.
-- =====================================================================
USE QL_DienThoai;
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- 1. Thêm trạng thái đơn 'TraHang' và trạng thái tiền 'ChoHoanTien'
IF OBJECT_ID(N'dbo.CK_DonHang_TTThanhToan') IS NULL
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRAN;
    DECLARE @sql NVARCHAR(MAX) = N'';
    SELECT @sql += N'ALTER TABLE dbo.DonHang DROP CONSTRAINT ' + QUOTENAME(cc.name) + N';'
    FROM sys.check_constraints cc
    JOIN sys.columns c ON c.object_id = cc.parent_object_id AND c.column_id = cc.parent_column_id
    WHERE cc.parent_object_id = OBJECT_ID(N'dbo.DonHang') AND c.name IN (N'TrangThai', N'TrangThaiThanhToan');
    EXEC sp_executesql @sql;

    -- trước đây 'HoanTien' nghĩa là "cần hoàn tiền", nay tách thành 'ChoHoanTien' và 'HoanTien' (đã hoàn)
    UPDATE dbo.DonHang SET TrangThaiThanhToan = 'ChoHoanTien' WHERE TrangThaiThanhToan = 'HoanTien';

    ALTER TABLE dbo.DonHang ADD CONSTRAINT CK_DonHang_TrangThai
        CHECK (TrangThai IN ('ChoXacNhan','DaXacNhan','DangGiao','HoanTat','DaHuy','TraHang'));
    ALTER TABLE dbo.DonHang ADD CONSTRAINT CK_DonHang_TTThanhToan
        CHECK (TrangThaiThanhToan IN ('ChuaThanhToan','DaThanhToan','ChoHoanTien','HoanTien'));
    COMMIT;
END
GO

-- 2. Đổi trạng thái đơn. @KhachHangId khác NULL = khách tự hủy (chỉ đơn của mình, đang chờ xác nhận)
CREATE OR ALTER PROCEDURE sp_CapNhatTrangThaiDon
    @DonHangId INT,
    @TrangThaiMoi VARCHAR(20),
    @NguoiCapNhatId INT,
    @GhiChu NVARCHAR(200) = NULL,
    @KhachHangId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Cu VARCHAR(20), @PT VARCHAR(10), @TT VARCHAR(20), @KM INT, @Ma VARCHAR(20),
            @Chu INT, @NgayGiao DATETIME2, @SoNgayTra INT = 7;

    BEGIN TRAN;
    SELECT @Cu = TrangThai, @PT = PhuongThucThanhToan, @TT = TrangThaiThanhToan,
           @KM = KhuyenMaiId, @Ma = MaDonHang, @Chu = NguoiDungId, @NgayGiao = NgayGiaoXong
    FROM DonHang WITH (UPDLOCK, ROWLOCK) WHERE Id = @DonHangId;

    IF @Cu IS NULL OR (@KhachHangId IS NOT NULL AND @Chu <> @KhachHangId)
        THROW 50010, N'Không tìm thấy đơn hàng', 1;
    IF @KhachHangId IS NOT NULL AND (@Cu <> 'ChoXacNhan' OR @TrangThaiMoi <> 'DaHuy')
        THROW 50014, N'Đơn đã được cửa hàng xử lý, vui lòng liên hệ cửa hàng để hủy', 1;
    IF NOT ( (@Cu = 'ChoXacNhan' AND @TrangThaiMoi IN ('DaXacNhan','DaHuy'))
          OR (@Cu = 'DaXacNhan'  AND @TrangThaiMoi IN ('DangGiao','DaHuy'))
          OR (@Cu = 'DangGiao'   AND @TrangThaiMoi IN ('HoanTat','DaHuy'))   -- DaHuy ở đây = giao thất bại
          OR (@Cu = 'HoanTat'    AND @TrangThaiMoi = 'TraHang') )
        THROW 50011, N'Không thể chuyển sang trạng thái này', 1;

    IF @PT = 'QR' AND @TT <> 'DaThanhToan' AND @TrangThaiMoi IN ('DaXacNhan','DangGiao','HoanTat')
        THROW 50012, N'Đơn QR chưa được thanh toán', 1;

    IF @TrangThaiMoi = 'HoanTat' AND EXISTS (
        SELECT 1
        FROM ChiTietDonHang ct
        JOIN BienTheSanPham bt ON bt.Id = ct.BienTheId
        JOIN SanPham sp ON sp.Id = bt.SanPhamId
        WHERE ct.DonHangId = @DonHangId AND sp.LoaiId = 1
          AND (SELECT COUNT(*) FROM ImeiSanPham i WHERE i.ChiTietDonHangId = ct.Id) < ct.SoLuong)
        THROW 50013, N'Vui lòng gán đủ IMEI trước khi hoàn tất đơn', 1;

    IF @TrangThaiMoi = 'TraHang' AND DATEDIFF(DAY, @NgayGiao, SYSDATETIME()) > @SoNgayTra
        THROW 50015, N'Đơn đã quá 7 ngày kể từ khi giao, không thể trả hàng', 1;

    IF @TrangThaiMoi IN ('DaHuy','TraHang')
    BEGIN
        UPDATE bt SET bt.SoLuongTon = bt.SoLuongTon + ct.SoLuong
        FROM BienTheSanPham bt JOIN ChiTietDonHang ct ON ct.BienTheId = bt.Id
        WHERE ct.DonHangId = @DonHangId;

        INSERT INTO LichSuTonKho (BienTheId, SoLuongThayDoi, LyDo, DonHangId)
        SELECT ct.BienTheId, ct.SoLuong,
               CASE @TrangThaiMoi WHEN 'DaHuy' THEN N'Hoàn kho do hủy đơn ' ELSE N'Hoàn kho do trả hàng đơn ' END + @Ma,
               @DonHangId
        FROM ChiTietDonHang ct WHERE ct.DonHangId = @DonHangId;

        -- gỡ IMEI để máy có thể gán cho đơn khác
        DELETE i FROM ImeiSanPham i
        JOIN ChiTietDonHang ct ON ct.Id = i.ChiTietDonHangId
        WHERE ct.DonHangId = @DonHangId;

        IF @TrangThaiMoi = 'DaHuy' AND @KM IS NOT NULL
        BEGIN
            UPDATE KhuyenMai SET DaDung = DaDung - 1 WHERE Id = @KM;
            DELETE FROM KhuyenMaiSuDung WHERE DonHangId = @DonHangId;   -- trả lại lượt dùng cho khách
        END

        UPDATE DonHang
        SET TrangThai = @TrangThaiMoi,
            TrangThaiThanhToan = CASE WHEN @TT = 'DaThanhToan' THEN 'ChoHoanTien' ELSE @TT END
        WHERE Id = @DonHangId;
    END
    ELSE IF @TrangThaiMoi = 'HoanTat'
    BEGIN
        UPDATE DonHang
        SET TrangThai = 'HoanTat', NgayGiaoXong = SYSDATETIME(),
            TrangThaiThanhToan = CASE WHEN @PT = 'COD' THEN 'DaThanhToan' ELSE TrangThaiThanhToan END,
            NgayThanhToan = CASE WHEN @PT = 'COD' AND NgayThanhToan IS NULL THEN SYSDATETIME() ELSE NgayThanhToan END
        WHERE Id = @DonHangId;

        IF @PT = 'COD' AND @TT <> 'DaThanhToan'
            INSERT INTO ThanhToanGiaoDich (DonHangId, PhuongThuc, SoTien, NguoiXacNhanId)
            SELECT Id, 'COD', TongThanhToan, @NguoiCapNhatId FROM DonHang WHERE Id = @DonHangId;

        -- Bảo hành tính từ ngày giao xong
        UPDATE i
        SET i.NgayBan = CAST(SYSDATETIME() AS DATE),
            i.NgayHetBaoHanh = DATEADD(MONTH, sp.BaoHanhThang, CAST(SYSDATETIME() AS DATE))
        FROM ImeiSanPham i
        JOIN ChiTietDonHang ct ON ct.Id = i.ChiTietDonHangId
        JOIN BienTheSanPham bt ON bt.Id = ct.BienTheId
        JOIN SanPham sp ON sp.Id = bt.SanPhamId
        WHERE ct.DonHangId = @DonHangId;
    END
    ELSE
        UPDATE DonHang SET TrangThai = @TrangThaiMoi WHERE Id = @DonHangId;

    INSERT INTO DonHangLichSu (DonHangId, TrangThai, GhiChu, NguoiCapNhatId)
    VALUES (@DonHangId, @TrangThaiMoi, @GhiChu, @NguoiCapNhatId);
    COMMIT;
END
GO

-- 3. Admin xác nhận đã chuyển tiền hoàn cho khách
CREATE OR ALTER PROCEDURE sp_XacNhanHoanTien
    @DonHangId INT,
    @NguoiXacNhanId INT,
    @GhiChu NVARCHAR(200)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRAN;
    UPDATE DonHang SET TrangThaiThanhToan = 'HoanTien'
    WHERE Id = @DonHangId AND TrangThaiThanhToan = 'ChoHoanTien';
    IF @@ROWCOUNT = 0 THROW 50016, N'Đơn không ở trạng thái chờ hoàn tiền', 1;

    INSERT INTO DonHangLichSu (DonHangId, TrangThai, GhiChu, NguoiCapNhatId)
    SELECT Id, TrangThai, @GhiChu, @NguoiXacNhanId FROM DonHang WHERE Id = @DonHangId;
    COMMIT;
END
GO

-- 4. VNPay báo đã trả tiền cho một đơn đã bị hủy: ghi nhận giao dịch và chuyển sang chờ hoàn tiền
CREATE OR ALTER PROCEDURE sp_GhiNhanTienDonDaHuy
    @DonHangId INT,
    @MaGiaoDich VARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRAN;
    UPDATE DonHang SET TrangThaiThanhToan = 'ChoHoanTien', NgayThanhToan = SYSDATETIME()
    WHERE Id = @DonHangId AND TrangThai = 'DaHuy' AND TrangThaiThanhToan = 'ChuaThanhToan'
      AND PhuongThucThanhToan = 'QR';
    IF @@ROWCOUNT = 1
    BEGIN
        INSERT INTO ThanhToanGiaoDich (DonHangId, PhuongThuc, SoTien, MaGiaoDich, NoiDungCK)
        SELECT Id, 'QR', TongThanhToan, @MaGiaoDich, MaDonHang FROM DonHang WHERE Id = @DonHangId;

        INSERT INTO DonHangLichSu (DonHangId, TrangThai, GhiChu)
        VALUES (@DonHangId, 'DaHuy', N'Nhận được tiền sau khi đơn đã hủy, chờ hoàn tiền');
    END
    COMMIT;
END
GO
