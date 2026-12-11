# ERP – Mua bán, Kho & Kế toán

Ứng dụng web full-stack mô phỏng các phân hệ **Mua hàng – Bán hàng – Kho – Công nợ – Kế toán** của một hệ thống ERP.
Backend dùng **.NET 8 (Clean Architecture + CQRS)**, frontend dùng **Vue 3 + Pinia**. Dữ liệu nghiệp vụ nằm trên **SQL Server**, nhật ký thao tác trên **MongoDB**, cache trên **Redis** và job nền chạy bằng **Hangfire**. Toàn bộ chạy bằng **Docker Compose**.

> Mục tiêu: một dự án nhỏ nhưng đủ các bài toán thật của ERP: CRUD dữ liệu gốc, quy trình duyệt nhiều bước theo vai trò, ghi sổ kho có transaction, báo cáo bằng stored procedure, audit log và job định kỳ.

---

## 1. Hệ thống làm được gì?

### 1.1. Dữ liệu gốc (CRUD đầy đủ)

Mọi danh mục đều có **thêm / sửa / xoá / xem chi tiết / tìm kiếm / lọc / sắp xếp / phân trang phía server**, validate ở cả FE và BE.

| Danh mục | Ghi chú nghiệp vụ |
|---|---|
| Danh mục sản phẩm | Mã duy nhất. Không cho xoá khi còn sản phẩm. |
| Sản phẩm | SKU duy nhất, giá vốn / giá bán, **ngưỡng tồn tối thiểu**. Đã phát sinh giao dịch thì chỉ được ngừng kinh doanh, không xoá. |
| Nhà cung cấp | MST, **hạn thanh toán (ngày)** để tính nợ quá hạn. Đã có đơn mua / phiếu chi thì chỉ được ngừng hợp tác. |
| Kho | Nhiều kho (HN, HCM). Đã phát sinh giao dịch thì chỉ được ngừng hoạt động. |
| Phiếu chi NCC | Số phiếu tự sinh `PCyyMM-0001`. Không cho chi vượt số đang nợ (trả 422). |
| Người dùng | Chỉ Admin. Mật khẩu băm **BCrypt**. Không cho xoá chính mình hay tự khoá / tự hạ quyền Admin đang đăng nhập. |

### 1.2. Quy trình đơn mua hàng (workflow duyệt)

```
 Nháp ──Gửi duyệt──▶ Chờ duyệt ──Duyệt──▶ Đã duyệt ──Nhập kho──▶ Đã nhập kho
   ▲                    │                    │
   │                 Từ chối                Huỷ
   └──Mở lại── Từ chối ◀┘
```

- **Nhân viên mua hàng (Staff)** tạo đơn nhiều dòng hàng (số đơn tự sinh `POyyMM-0001`), sửa khi còn Nháp, gửi duyệt.
- **Quản lý (Manager)** duyệt hoặc từ chối. Từ chối bắt buộc có lý do. **Người gửi không được tự duyệt đơn của mình.**
- **Thủ kho (Warehouse)** bấm *Nhập kho*. Trong **một transaction**, hệ thống cộng tồn từng dòng hàng, ghi sổ kho (`PurchaseReceipt`) và chuyển đơn sang *Đã nhập kho*. Lỗi ở bất kỳ dòng nào thì rollback toàn bộ.
- Các quy tắc chuyển trạng thái nằm trong **Domain** (`PurchaseOrder.Submit/Approve/Reject/...`). Gọi sai trạng thái thì trả **422**.

### 1.3. Kho

- **Tồn kho** theo từng kho × sản phẩm, đánh dấu hàng *sắp hết* (dưới ngưỡng).
- **Xuất kho**, **chuyển kho** (trừ kho nguồn, cộng kho đích trong 1 transaction) và **điều chỉnh tồn** khi kiểm kê (bắt buộc lý do).
- Không cho xuất âm kho. Domain chặn, thêm `CHECK (Quantity >= 0)` trong DB và **optimistic concurrency** (`rowversion`) để 2 người cùng xuất không làm sai tồn.
- **Sổ kho**: mọi biến động đều ghi `StockTransaction` (loại, số lượng ±, tồn sau, chứng từ, người ghi).

### 1.4. Công nợ & báo cáo

- **Công nợ phải trả** = tổng tiền các đơn *đã nhập kho* − tổng phiếu chi. **Quá hạn** tính theo hạn thanh toán của từng NCC. Chạy bằng stored procedure `sp_GetSupplierDebt`.
- **Định giá tồn kho** (`sp_GetInventoryValuation`), **hàng dưới ngưỡng** (view `vw_LowStockProducts`), **dashboard** (`sp_GetDashboardSummary`, cache Redis 5 phút).
- **Job Hangfire** `LowStockAlertJob` chạy 07:00 hằng ngày, quét hàng dưới ngưỡng và ghi cảnh báo. Có thể chạy tay qua API hoặc dashboard `/hangfire`.

### 1.5. Nhật ký thao tác (Audit log)

Mọi thay đổi dữ liệu (thêm / sửa / xoá) được **EF Core `SaveChangesInterceptor`** tự động ghi vào **MongoDB**: ai, lúc nào, bảng nào, giá trị cũ → mới. Trường nhạy cảm như `PasswordHash` được che. Có màn hình tra cứu và thống kê bằng **aggregation pipeline** (theo đối tượng, hành động, người dùng, ngày). Log tự xoá sau 365 ngày (TTL index).

### 1.6. Phân quyền

| Vai trò | Quyền chính |
|---|---|
| **Admin** | Toàn quyền, quản lý người dùng |
| **Manager** | Duyệt / từ chối đơn, công nợ, phiếu chi, xoá dữ liệu gốc, xem audit log |
| **Staff** | Tạo / sửa dữ liệu gốc, tạo và gửi đơn mua |
| **Warehouse** | Nhập kho, xuất / chuyển / điều chỉnh tồn |

Xác thực bằng **JWT**, phân quyền bằng **policy** (`Policies.cs`). FE ẩn menu và nút theo cùng bộ quyền, nhưng BE vẫn kiểm tra lại.

---

## 2. Kiến trúc

```
backend/
├─ src/
│  ├─ MiniErp.Domain          Entity, enum, quy tắc nghiệp vụ (không phụ thuộc gì)
│  ├─ MiniErp.Application     CQRS: Command/Query + Handler (MediatR), Validator (FluentValidation),
│  │                          interface (IAppDbContext, ICacheService, IAuditLogService...)
│  ├─ MiniErp.Infrastructure  EF Core + SQL Server, migration, stored procedure, MongoDB, Redis,
│  │                          JWT/BCrypt, Hangfire job, seed dữ liệu
│  └─ MiniErp.Api             Controller mỏng, middleware lỗi (ProblemDetails), JWT, Swagger, health check
└─ tests/
   ├─ MiniErp.UnitTests         Domain workflow + handler (SQLite in-memory)
   └─ MiniErp.IntegrationTests  Gọi API thật qua WebApplicationFactory
frontend/                     Vue 3 + TypeScript + Vite + Pinia + Vue Router + Element Plus
docker-compose.yml            sqlserver, mongo, redis, api, web (nginx)
```

**Luồng một request:** `Controller → MediatR → ValidationBehavior (FluentValidation) → Handler → IAppDbContext (EF Core) → SQL Server`. Khi `SaveChanges`, interceptor tự điền `CreatedBy/UpdatedBy` và đẩy audit log sang MongoDB. Exception được middleware đổi thành `ProblemDetails`:

| Exception | HTTP |
|---|---|
| ValidationException | 400 (kèm `errors` theo từng field) |
| Sai đăng nhập / thiếu token | 401 |
| Không đủ quyền | 403 |
| NotFoundException | 404 |
| ConflictException, trùng mã, concurrency | 409 |
| DomainException (sai quy trình, âm kho) | 422 |

### Điểm kỹ thuật đáng chú ý

- **Lọc / sắp xếp trên entity rồi mới project sang DTO**, để EF dịch được toàn bộ sang SQL (phân trang thật ở DB, không kéo hết về RAM).
- **Transaction + execution strategy** (`ExecuteInTransactionAsync`) cho nhập kho, chuyển kho, xuất kho. An toàn với retry khi SQL Server tạm lỗi.
- **Migration EF Core** gồm 2 bước: `InitialCreate` (bảng, index, FK, check constraint) và `AddReportingObjects` (stored procedure, view, function bằng T-SQL, có `Down` đầy đủ).
- **Index**: unique theo mã / SKU / username, composite `(WarehouseId, ProductId)`, `(SupplierId, OrderDate)`, `(ProductId, CreatedAt)`.
- **Cache Redis có version theo vùng**: khi dữ liệu sản phẩm đổi thì tăng version vùng `products`, mọi key cũ tự hết hiệu lực mà không cần `KEYS *`.
- **Chạy được không cần SQL Server**: `Database:Provider=Sqlite` cùng audit / cache in-memory, dùng cho test và CI.

---

## 3. Chạy dự án

### Cách 1: Docker (khuyến nghị)

```bash
docker compose up -d --build
```

| Dịch vụ | URL |
|---|---|
| Web | http://localhost:8080 |
| Swagger | http://localhost:5080/swagger |
| Hangfire dashboard | http://localhost:5080/hangfire |
| Health check | http://localhost:5080/health |

API tự tạo database, chạy migration và seed dữ liệu mẫu ở lần khởi động đầu.

### Cách 2: Chạy từng phần khi dev

```bash
docker compose up -d sqlserver mongo redis      # hạ tầng
cd backend && dotnet run --project src/MiniErp.Api --urls http://localhost:5080
cd frontend && npm install && npm run dev        # http://localhost:5173 (proxy /api → 5080)
```

### Chạy test

```bash
cd backend && dotnet test      # 19 unit test + 9 integration test, không cần Docker
```

### Tài khoản demo

Mật khẩu chung: `Password@123`

| Username | Vai trò |
|---|---|
| `admin` | Quản trị |
| `manager` | Quản lý (duyệt đơn) |
| `staff` | Nhân viên mua hàng |
| `warehouse` | Thủ kho |

**Kịch bản demo nhanh:** đăng nhập `staff`, tạo đơn mua rồi gửi duyệt. Đăng nhập `manager` và duyệt đơn (thử bằng `staff` sẽ bị 403). Đăng nhập `warehouse` và nhập kho, tồn kho và sổ kho tăng. Đăng nhập `manager`, xem công nợ, lập phiếu chi, rồi xem nhật ký thao tác.

---

## 4. Danh sách API

Tất cả cần `Authorization: Bearer <token>`, trừ login. Các API danh sách nhận `page`, `pageSize`, `search`, `sortBy`, `sortDesc` cùng bộ lọc riêng.

| Nhóm | Endpoint |
|---|---|
| Auth | `POST /api/auth/login`, `GET /api/auth/me` |
| Danh mục SP | `GET/POST /api/categories`, `GET/PUT/DELETE /api/categories/{id}` |
| Sản phẩm | `GET/POST /api/products`, `GET/PUT/DELETE /api/products/{id}`, `GET /api/products/lookup` |
| Nhà cung cấp | `GET/POST /api/suppliers`, `GET/PUT/DELETE /api/suppliers/{id}` |
| Kho | `GET/POST /api/warehouses`, `GET/PUT/DELETE /api/warehouses/{id}` |
| Đơn mua | `GET/POST /api/purchase-orders`, `GET/PUT/DELETE /api/purchase-orders/{id}` |
| Workflow đơn | `POST /api/purchase-orders/{id}/submit` · `approve` · `reject` · `reopen` · `cancel` · `receive` |
| Tồn kho | `GET /api/inventory/stock`, `GET /api/inventory/transactions`, `POST /api/inventory/issue` · `transfer` · `adjust` |
| Phiếu chi | `GET/POST /api/supplier-payments`, `GET/PUT/DELETE /api/supplier-payments/{id}` |
| Người dùng | `GET/POST /api/users`, `GET/PUT/DELETE /api/users/{id}` (Admin) |
| Báo cáo | `GET /api/reports/dashboard` · `inventory-valuation` · `low-stock` · `supplier-debt`, `POST /api/reports/low-stock/run-alert` |
| Audit log | `GET /api/audit-logs`, `GET /api/audit-logs/stats` |

Chi tiết request và response xem ở Swagger.

---

## 5. Công nghệ

**Backend:** .NET 8, ASP.NET Core Web API, EF Core 8 (SQL Server / SQLite), MediatR 12, FluentValidation 11, MongoDB.Driver, StackExchange.Redis (IDistributedCache), Hangfire, JWT Bearer, BCrypt, Swashbuckle, HealthChecks
**Frontend:** Vue 3 (Composition API, `<script setup>`), TypeScript, Vite, Pinia, Vue Router, Element Plus, Axios
**Test:** xUnit, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing
**DevOps:** Docker multi-stage, Docker Compose, nginx (reverse proxy `/api`), GitHub Actions (build, test, build image)

## Bản demo trên Vercel + Render

- `ASPNETCORE_ENVIRONMENT=Demo` (`appsettings.Demo.json`): SQLite trong container, không cần SQL Server / Redis / MongoDB / Hangfire, seed dữ liệu mẫu mỗi lần khởi động. Báo cáo dùng bản LINQ thay cho stored procedure.
- Giao diện build với `VITE_BASE=/erp/` để chạy dưới đường dẫn con; router và axios đọc `import.meta.env.BASE_URL`, nên mặc định vẫn chạy ở `/`.
- Cấu hình deploy (Render Blueprint, Vercel) nằm ở repo [hanlo-dotnet](https://github.com/ductt92/hanlo-dotnet), deploy chung với Hán Lộ.
