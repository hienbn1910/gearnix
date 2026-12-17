import { Route, Routes } from 'react-router'
import { HomeRedirect } from './components/HomeRedirect'
import { RequireAdmin } from './components/RequireAdmin'
import { RequireStaff } from './components/RequireStaff'
import { CategoriesPage } from './pages/CategoriesPage'
import { GoodsReceiptPage } from './pages/GoodsReceiptPage'
import { LoginPage } from './pages/LoginPage'
import { NotFoundPage } from './pages/NotFoundPage'
import { NewProductPage } from './pages/NewProductPage'
import { OrderPage } from './pages/OrderPage'
import { OrdersPage } from './pages/OrdersPage'
import { ProductPage } from './pages/ProductPage'
import { ProductsPage } from './pages/ProductsPage'
import { StockAdjustmentPage } from './pages/StockAdjustmentPage'
import { StockLedgerPage } from './pages/StockLedgerPage'
import { StockPage } from './pages/StockPage'
import { WarehousesPage } from './pages/WarehousesPage'

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route element={<RequireStaff />}>
        <Route path="/" element={<HomeRedirect />} />
        {/* Warehouse staff and Admins */}
        <Route path="/orders" element={<OrdersPage />} />
        <Route path="/orders/:id" element={<OrderPage />} />
        <Route path="/stock" element={<StockPage />} />
        <Route path="/stock/ledger" element={<StockLedgerPage />} />
        <Route path="/stock/receipts/new" element={<GoodsReceiptPage />} />
        {/* Admins only */}
        <Route element={<RequireAdmin />}>
          <Route path="/products" element={<ProductsPage />} />
          <Route path="/products/new" element={<NewProductPage />} />
          <Route path="/products/:id" element={<ProductPage />} />
          <Route path="/categories" element={<CategoriesPage />} />
          <Route path="/warehouses" element={<WarehousesPage />} />
          <Route path="/stock/adjust" element={<StockAdjustmentPage />} />
        </Route>
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
