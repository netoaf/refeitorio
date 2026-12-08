using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using refeitorio.ViewModels;
using refeitorio.Services;

namespace refeitorio.Controllers
{
    public class AdminController : Controller
    {
        private readonly AdminService _adminService;
        private readonly AuthService _authService;
        private readonly OrderService _orderService;

        public AdminController(AdminService adminService, AuthService authService, OrderService orderService)
        {
            _adminService = adminService;
            _authService = authService;
            _orderService = orderService;
        }

        // Every action in this controller requires the role, including POST handlers.
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (!await IsAdmin())
            {
                TempData["Error"] = "Acesso negado. Apenas administradores podem aceder a esta área.";
                context.Result = RedirectToAction("Index", "Products");
                return;
            }
            await next();
        }

        private async Task<bool> IsAdmin()
        {
            var userId = HttpContext.Session.GetInt32("StudentId");
            if (userId == null) return false;

            var user = await _authService.GetUserById(userId.Value);
            return user?.UserType == "Admin";
        }

        public async Task<IActionResult> Index()
        {
            if (!await IsAdmin())
            {
                TempData["Error"] = "Acesso negado. Apenas administradores podem acessar esta área.";
                return RedirectToAction("Index", "Home");
            }
            
            var userId = HttpContext.Session.GetInt32("StudentId");
            var currentUser = await _authService.GetUserById(userId.Value);
            ViewBag.Balance = currentUser?.Balance;
            ViewBag.ProfileImage = currentUser?.ProfileImage;

            // Simple counts for the dashboard, all from data the app already has
            var users = await _adminService.GetAllUsersAsync();
            var products = await _adminService.GetAllProductsAsync();
            var orders = await _orderService.GetAllOrdersAsync();
            var menus = await _adminService.GetAllWeeklyMenuItemsAsync();
            var today = DateTime.Today;
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            if (today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) monday = monday.AddDays(7);
            ViewBag.Students = users.Count(u => u.UserType == "Student");
            ViewBag.Staff = users.Count(u => u.UserType == "Staff");
            ViewBag.Admins = users.Count(u => u.UserType == "Admin");
            ViewBag.Products = products.Count;
            ViewBag.LowStock = products.Count(p => p.Stock <= 5);
            ViewBag.Pending = orders?.Count(o => o.Status == "Pending") ?? 0;
            ViewBag.MenuDays = menus.Where(m => m.MenuDate.Date >= monday && m.MenuDate.Date <= monday.AddDays(4)).Select(m => m.MenuDate.Date).Distinct().Count();
            ViewBag.MenuWeek = monday;
                        return View();
        }

        // Dicionário com os dias da semana (só dias úteis)
        private static Dictionary<int, string> DaysOfWeekDict => new()
        {
            [(int)DayOfWeek.Monday] = "Segunda-feira",
            [(int)DayOfWeek.Tuesday] = "Terça-feira",
            [(int)DayOfWeek.Wednesday] = "Quarta-feira",
            [(int)DayOfWeek.Thursday] = "Quinta-feira",
            [(int)DayOfWeek.Friday] = "Sexta-feira"
        };

        public async Task<IActionResult> Students()
        {
            if (!await IsAdmin())
            {
                TempData["Error"] = "Acesso negado. Apenas administradores podem acessar esta área.";
                return RedirectToAction("Index", "Home");
            }
            
            var userId = HttpContext.Session.GetInt32("StudentId");
            var currentUser = await _authService.GetUserById(userId.Value);
            ViewBag.Balance = currentUser?.Balance;
            ViewBag.ProfileImage = currentUser?.ProfileImage;
            
            var users = await _adminService.GetAllUsersAsync();
            return View(users);
        }

        private static readonly Dictionary<string, string> RoleNames = new()
        {
            ["Student"] = "Aluno",
            ["Staff"] = "Funcionário",
            ["Admin"] = "Admin"
        };

        [HttpGet]
        public IActionResult CreateStudent()
        {
            ViewBag.Roles = RoleNames;
            return View(new UserViewModel());
        }

        [HttpPost]
        public async Task<IActionResult> CreateStudent(UserViewModel user, string Password, string Balance)
        {
            ViewBag.Roles = RoleNames;
            if (!RoleNames.ContainsKey(user.UserType ?? ""))
            {
                ModelState.AddModelError("", "Escolhe um tipo de conta da lista.");
                return View(user);
            }
            decimal startBalance = 0;
            if (!string.IsNullOrWhiteSpace(Balance) && (!TryParseDecimal(Balance, out startBalance) || startBalance < 0))
            {
                ModelState.AddModelError("", "O saldo inicial tem de ser um valor igual ou maior que 0, por exemplo 10,50.");
                return View(user);
            }

            var (created, error) = await _adminService.CreateUserAsync(user, Password);
            if (created == null)
            {
                ModelState.AddModelError("", error);
                return View(user);
            }
            if (startBalance > 0)
                await _adminService.AddUserBalanceAsync(created.Id, startBalance);

            TempData["Success"] = $"Conta de {created.Name} criada.";
            return RedirectToAction("Students");
        }

        [HttpGet]
        public async Task<IActionResult> EditStudent(int id)
        {
            var user = await _adminService.GetUserByIdAsync(id);
            if (user == null) return NotFound();
            ViewBag.Roles = RoleNames;
            return View(user);
        }

        [HttpPost]
        public async Task<IActionResult> EditStudent(UserViewModel user, string Balance)
        {
            ViewBag.Roles = RoleNames;
            var current = await _adminService.GetUserByIdAsync(user.Id);
            if (current == null) return NotFound();
            if (!RoleNames.ContainsKey(user.UserType ?? ""))
            {
                ModelState.AddModelError("", "Escolhe um tipo de conta da lista.");
                return View(user);
            }
            if (!TryParseDecimal(Balance, out var newBalance) || newBalance < 0)
            {
                ModelState.AddModelError("", "O saldo tem de ser um valor igual ou maior que 0, por exemplo 10,50.");
                return View(user);
            }
            // Admins cannot remove their own admin role by accident
            if (user.Id == HttpContext.Session.GetInt32("StudentId") && user.UserType != "Admin")
            {
                ModelState.AddModelError("", "Não podes tirar a ti próprio o papel de admin.");
                return View(user);
            }

            // Only the fields the form edits change; the rest is kept from the saved account
            current.Name = user.Name;
            current.UserNumber = user.UserNumber;
            current.UserType = user.UserType;
            if (!await _adminService.UpdateUserAsync(current))
            {
                ModelState.AddModelError("", "Não foi possível guardar as alterações.");
                return View(user);
            }
            // The API has no "set balance", so the difference is added (or removed)
            var delta = newBalance - current.Balance;
            if (delta != 0)
                await _adminService.AddUserBalanceAsync(current.Id, delta);

            TempData["Success"] = $"Conta de {current.Name} atualizada.";
            return RedirectToAction("Students");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteStudent(int id)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            string message;
            bool success = false;

            if (id == HttpContext.Session.GetInt32("StudentId"))
                message = "Não podes apagar a tua própria conta.";
            else if (await _adminService.DeleteUserAsync(id))
            {
                success = true;
                message = "Conta apagada.";
            }
            else
                message = "Não foi possível apagar a conta.";

            if (isAjax)
                return Json(new { success, message, removeElement = success ? $"#user-{id}" : null });

            TempData[success ? "Success" : "Error"] = message;
            return RedirectToAction("Students");
        }

                public async Task<IActionResult> Products()
        {
            var userId = HttpContext.Session.GetInt32("StudentId");
            var currentUser = await _authService.GetUserById(userId.Value);
            ViewBag.Balance = currentUser?.Balance;
            ViewBag.ProfileImage = currentUser?.ProfileImage;
            
            var products = await _adminService.GetAllProductsAsync();
            var categories = await _adminService.GetAllCategoriesAsync();
            
            // Criar dicionário de IDs de categorias para nomes
            ViewBag.CategoryNames = categories.ToDictionary(c => c.Id, c => c.Name);
            
            return View(products);
        }

        [HttpGet]
        public async Task<IActionResult> CreateProduct()
        {
            ViewBag.Categories = await _adminService.GetAllCategoriesAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> CreateProduct(ProductViewModel product, string[] allergens, string Price)
        {
            product.Allergens = string.Join(", ", allergens ?? Array.Empty<string>());
            if (TryParseDecimal(Price, out var price)) product.Price = price;
            var createdProduct = await _adminService.CreateProductAsync(product);
            
            if (createdProduct == null)
            {
                ModelState.AddModelError("", "Erro ao criar produto");
                ViewBag.Categories = await _adminService.GetAllCategoriesAsync();
                return View(product);
            }
            
            return RedirectToAction("Products");
        }

        [HttpGet]
        public async Task<IActionResult> EditProduct(int id)
        {
            ViewBag.Categories = await _adminService.GetAllCategoriesAsync();
            var product = await _adminService.GetProductByIdAsync(id);
            if (product == null) return NotFound();
            return View(product);
        }

        [HttpPost]
        public async Task<IActionResult> EditProduct(ProductViewModel product, string[] allergens, string Price)
        {
            product.Allergens = string.Join(", ", allergens ?? Array.Empty<string>());
            if (TryParseDecimal(Price, out var price)) product.Price = price;
            var success = await _adminService.UpdateProductAsync(product);
            
            if (!success)
            {
                ModelState.AddModelError("", "Erro ao atualizar produto");
                ViewBag.Categories = await _adminService.GetAllCategoriesAsync();
                return View(product);
            }
            
            return RedirectToAction("Products");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            
            var success = await _adminService.DeleteProductAsync(id);
            
            if (success)
            {
                if (isAjax)
                    return Json(new { success = true, message = "Produto apagado.", removeElement = $"#product-{id}" });
            }
            else if (isAjax)
            {
                return Json(new { success = false, message = "Não foi possível apagar o produto. Pode estar numa ementa ou num pedido." });
            }
            
            return RedirectToAction("Products");
        }

        public async Task<IActionResult> Categories()
        {
            var userId = HttpContext.Session.GetInt32("StudentId");
            var currentUser = await _authService.GetUserById(userId.Value);
            ViewBag.Balance = currentUser?.Balance;
            ViewBag.ProfileImage = currentUser?.ProfileImage;
            
            var categories = await _adminService.GetAllCategoriesAsync();
            return View(categories);
        }

        [HttpGet]
        public IActionResult CreateCategory()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> CreateCategory(CategoryViewModel category)
        {
            var createdCategory = await _adminService.CreateCategoryAsync(category);
            
            if (createdCategory == null)
            {
                ModelState.AddModelError("", "Erro ao criar categoria");
                return View(category);
            }
            
            return RedirectToAction("Categories");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            // Permite apagar categorias via Fetch sem recarregar a página
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            
            var success = await _adminService.DeleteCategoryAsync(id);
            
            if (success)
            {
                if (isAjax)
                    return Json(new { success = true, message = "Categoria apagada.", removeElement = $"#category-{id}" });
            }
            else if (isAjax)
            {
                return Json(new { success = false, message = "Não foi possível apagar a categoria. Confirma que não tem produtos." });
            }
            
            return RedirectToAction("Categories");
        }

        public async Task<IActionResult> WeeklyMenu()
        {
            if (!await IsAdmin())
            {
                TempData["Error"] = "Acesso negado. Apenas administradores podem acessar esta área.";
                return RedirectToAction("Index", "Home");
            }
            
            var userId = HttpContext.Session.GetInt32("StudentId");
            var currentUser = await _authService.GetUserById(userId.Value);
            ViewBag.Balance = currentUser?.Balance;
            ViewBag.ProfileImage = currentUser?.ProfileImage;
            
            var menuItems = await _adminService.GetAllWeeklyMenuItemsAsync();
            var allProducts = await _adminService.GetAllProductsAsync();
            
            menuItems = menuItems
                .OrderByDescending(m => m.MenuDate)
                .ThenBy(m => m.IsVegetarian)
                .ToList();
            
            // Criar dicionário de produtos para cada item do menu
            var productsDict = new Dictionary<int, List<ProductViewModel>>();
            foreach (var menuItem in menuItems)
            {
                productsDict[menuItem.Id] = allProducts
                    .Where(p => menuItem.ProductIds.Contains(p.Id))
                    .ToList();
            }
            
            ViewBag.ProductsDict = productsDict;
            
            return View(menuItems);
        }

        [HttpGet]
        public async Task<IActionResult> CreateWeeklyMenuItem()
        {
            var products = await _adminService.GetAllProductsAsync();
            ViewBag.Products = products
                .Where(p => p.IsAvailable)
                .OrderBy(p => p.CategoryId)
                .ThenBy(p => p.Name)
                .ToList();

            ViewBag.DaysOfWeek = DaysOfWeekDict;

            return View();
        }


        [HttpPost]
        public async Task<IActionResult> CreateWeeklyMenuItem(WeeklyMenuItemViewModel menuItem, DateTime MenuDate, string Price, int MainDishId, int? SoupId, int? DessertId, int MaxTickets = 150)
        {
            menuItem.MenuDate = MenuDate.Date;
            menuItem.MaxReservations = MaxTickets;
            var error = await ValidateMenu(menuItem, Price, MainDishId, null);
            if (error != null)
            {
                TempData["Error"] = error;
                await FillMenuForm();
                return View(menuItem);
            }
            if (!await _adminService.CreateWeeklyMenuItemAsync(menuItem, MainDishId, SoupId, DessertId))
            {
                TempData["Error"] = "Não foi possível criar a ementa.";
                await FillMenuForm();
                return View(menuItem);
            }
            TempData["Success"] = $"Ementa de {menuItem.MenuDate:dd/MM} criada.";
            return RedirectToAction("WeeklyMenu");
        }

        // Shared checks for creating and editing a menu day
        private async Task<string?> ValidateMenu(WeeklyMenuItemViewModel menuItem, string Price, int mainDishId, int? editingId)
        {
            if (menuItem.MenuDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                return "A cantina não abre ao fim de semana: escolhe um dia de segunda a sexta.";
            if (mainDishId <= 0)
                return "Escolhe o prato principal.";
            if (!TryParseDecimal(Price, out var price) || price <= 0)
                return "Indica o preço do almoço, por exemplo 2,75.";
            menuItem.Price = price;
            var all = await _adminService.GetAllWeeklyMenuItemsAsync();
            if (all.Any(m => m.Id != editingId && m.MenuDate.Date == menuItem.MenuDate.Date && m.IsVegetarian == menuItem.IsVegetarian))
                return $"Já existe uma ementa {(menuItem.IsVegetarian ? "vegetariana" : "regular")} para {menuItem.MenuDate:dd/MM/yyyy}.";
            return null;
        }

        private async Task FillMenuForm()
        {
            var products = await _adminService.GetAllProductsAsync();
            ViewBag.Products = products.Where(p => p.IsAvailable).OrderBy(p => p.CategoryId).ThenBy(p => p.Name).ToList();
            ViewBag.DaysOfWeek = DaysOfWeekDict;
        }

        [HttpGet]
        public async Task<IActionResult> EditWeeklyMenuItem(int id)
        {
            var menuItem = await _adminService.GetWeeklyMenuItemByIdAsync(id);
            if (menuItem == null) return NotFound();

            var products = await _adminService.GetAllProductsAsync();
            ViewBag.Products = products
                .Where(p => p.IsAvailable)
                .OrderBy(p => p.CategoryId)
                .ThenBy(p => p.Name)
                .ToList();

            ViewBag.DaysOfWeek = DaysOfWeekDict;

            return View(menuItem);
        }

        [HttpPost]
        public async Task<IActionResult> EditWeeklyMenuItem(WeeklyMenuItemViewModel menuItem, DateTime MenuDate, string Price, int MainDishId, int? SoupId, int? DessertId, int MaxTickets = 150)
        {
            menuItem.MenuDate = MenuDate.Date;
            menuItem.MaxReservations = MaxTickets;
            var error = await ValidateMenu(menuItem, Price, MainDishId, menuItem.Id);
            if (error == null && !await _adminService.UpdateWeeklyMenuItemAsync(menuItem, MainDishId, SoupId, DessertId))
                error = "Não foi possível guardar a ementa.";
            if (error != null)
            {
                TempData["Error"] = error;
                await FillMenuForm();
                var current = await _adminService.GetWeeklyMenuItemByIdAsync(menuItem.Id);
                return View(current ?? menuItem);
            }
            TempData["Success"] = $"Ementa de {menuItem.MenuDate:dd/MM} atualizada.";
            return RedirectToAction("WeeklyMenu");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteWeeklyMenuItem(int id)
        {
            // Mesmo padrão: responder em JSON quando o pedido é AJAX
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            
            var success = await _adminService.DeleteWeeklyMenuItemAsync(id);
            
            if (success)
            {
                if (isAjax)
                    return Json(new { success = true, message = "Ementa apagada.", reload = true });
            }
            else if (isAjax)
            {
                return Json(new { success = false, message = "Não foi possível apagar a ementa." });
            }
            
            return RedirectToAction("WeeklyMenu");
        }
        private string GetDayName(DayOfWeek day)
        {
            return day switch
            {
                DayOfWeek.Monday => "Segunda-feira",
                DayOfWeek.Tuesday => "Terça-feira",
                DayOfWeek.Wednesday => "Quarta-feira",
                DayOfWeek.Thursday => "Quinta-feira",
                DayOfWeek.Friday => "Sexta-feira",
                _ => day.ToString()
            };
        }

        private bool TryParseDecimal(string input, out decimal result)
        {
            input = input?.Trim().Replace(',', '.') ?? string.Empty;
            return decimal.TryParse(input, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out result);
        }

    }
}
