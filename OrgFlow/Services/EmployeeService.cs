
using Microsoft.EntityFrameworkCore;
using OrgFlow.Data;
using OrgFlow.Dto;
using OrgFlow.Entities;




namespace OrgFlow.Services
{
    public class EmployeeService : IEmployeeService
    {
        private readonly AppDbContext _context;

        public EmployeeService(AppDbContext context)
        {
            _context = context;
        }
        public async Task<EmployeeResponseDto> CreateAsync(EmployeeCreateDto employeeCreateDto)
        {
            //Sicil numarası daha önce kullanılmış mı?
            bool exists = await _context.Employees.AnyAsync(e => e.RegistrationNumber == employeeCreateDto.RegistrationNumber);
            if (exists)
                throw new InvalidOperationException("Bu sicil numarası zaten kayıtlı");

            string ? managerName = null; //Yönetici adı null olabilir, çünkü en üst yöneticinin bir yöneticisi yoktur
            if (employeeCreateDto.ManagerId.HasValue)
            {
                // değişkeni burada tanımladığımmız için if yapısını parantez içine almamız gerekir

               managerName = await _context.Employees.Where(e => e.Id == employeeCreateDto.ManagerId.Value).Select(e => e.FirstName + " " + e.LastName).FirstOrDefaultAsync();    //bu linq sorgusuyla ID'nin ManagerID'ye eşit olup olmadığı ölçülür 

                if (managerName == null)
                    throw new KeyNotFoundException("Belirtilen Yönetici Bulunamadı");

            }
            var employee = new Employee
            {
                FirstName = employeeCreateDto.FirstName,
                LastName = employeeCreateDto.LastName,
                RegistrationNumber = employeeCreateDto.RegistrationNumber,
                ManagerId = employeeCreateDto.ManagerId,
            };
            //Çalışanı EF CORE'A ekle
             _context.Employees.Add(employee);
            //Değişiklikleri veritabanına kaydet.
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // İki istek aynı anda geldiyse AnyAsync kontrolünü ikisi de geçebilir;
                // veritabanındaki unique index ikinciyi reddeder → 500 yerine 409 dönsün
                throw new InvalidOperationException("Bu sicil numarası zaten kayıtlı");
            }
            return new EmployeeResponseDto
            {
                Id = employee.Id, //EmployeeResponseDto propertyleri employee bilgilerini aktarılıp ResponseDto ile döner
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                RegistrationNumber = employee.RegistrationNumber,
                ManagerId = employee.ManagerId,
                ManagerName = managerName
            };

        }







        public async Task<List<EmployeeResponseDto>> GetAllAsync()
        {
            //Veritabanındaki çalışanları getir
            return await _context.Employees.AsNoTracking().Select(e => new EmployeeResponseDto
            {
                Id = e.Id,
                FirstName = e.FirstName,
                LastName = e.LastName,
                RegistrationNumber = e.RegistrationNumber,
                ManagerId = e.ManagerId,
                ManagerName=e.Manager!=null?e.Manager.FirstName + " " + e.Manager.LastName : null //ManagerId null değilse ManagerName'i oluşturuyoruz, null ise ManagerName null olur


            }).ToListAsync();
        }


        public async Task<EmployeeResponseDto> GetByIdAsync(int id)
        {
            if (id <= 0) // id 0'dan küçük olamaz
                throw new ArgumentOutOfRangeException(nameof(id), "ID geçersiz");
            var employee = await _context.Employees.AsNoTracking().Where(e=>e.Id == id).Select(e => new EmployeeResponseDto
            {
                Id = e.Id,
                FirstName = e.FirstName,
                LastName = e.LastName,
                RegistrationNumber = e.RegistrationNumber,
                ManagerId = e.ManagerId,
                ManagerName = e.Manager != null ? e.Manager.FirstName + " " + e.Manager.LastName : null //ManagerId null değilse ManagerName'i oluşturuyoruz, null ise ManagerName null olur
            }).FirstOrDefaultAsync();
            if (employee == null)
                throw new KeyNotFoundException("Çalışan bulunamadı");
            return employee;
        }

        public async Task<List<EmployeeHierarchyDto>> GetHierarchyAsync() //Bu kısım henüz kafamda oturmadı yarın incelenilecek
        {
            var employees = await _context.Employees.AsNoTracking().Select(e
                => new EmployeeHierarchyDto
                {
                    Id = e.Id,
                    FirstName = e.FirstName,
                    LastName = e.LastName,
                    ManagerId = e.ManagerId,





                }

                ).ToListAsync();

            var dictionary = employees.ToDictionary(e => e.Id); //İşçileri anahtara dönüştürüyoruz

            var roots = new List<EmployeeHierarchyDto>(); //Ana yöneticileri tutacak liste

            // Çalışanın bir yöneticisi tanımlı mı(ManagerId null değil mi) diye bakıyoruz.
            // Tanımlıysa, bu Id'ye sahip yöneticinin dictionary'de bulunup bulunmadığını TryGetValue ile kontrol ediyoruz.
            // TryGetValue anahtar varsa true döner ve bulunan yöneticiyi "manager" değişkenine atar;
            // anahtar yoksa hata fırlatmaz, false döner ve manager null olur.
            // && kısa devre yapar: ManagerId null ise ikinci koşul hiç çalışmaz, bu yüzden .Value güvenle kullanılır.
            // Kısacası: "Yöneticisi var VE listede bulundu" ise if bloğuna girilir, çalışan yöneticinin altına eklenir.
            // Aksi halde (yöneticisi yok ya da bulunamadı) else bloğuna düşülür ve çalışan köke eklenir.

            foreach (var employee in employees)
            {


                if (employee.ManagerId.HasValue && dictionary.TryGetValue(employee.ManagerId.Value, out var manager))

                {

                    manager.Subordinates.Add(employee);
                }

                else
                    roots.Add(employee); // Yönetici olmayan işçileri kök listeye ekliyoruz    // Yöneticisi olmayan veya yöneticisi bulunamayan çalışanları köke ekliyoruz

            }





            return roots;

        }

        public async Task<EmployeeResponseDto> UpdateAsync(int employeeId, EmployeeUpdateDto employeeUpdateDto)
        {
            if (employeeId <= 0) // id 0'dan küçük mü diye kontrol ediyoruz
                throw new ArgumentOutOfRangeException(nameof(employeeId), "ID geçersiz"); // ID geçersizse hata fırlatıyoruz
            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId); // ID'ye göre işçiyi buluyoruz

            if (employee == null) // işçi bulunamazsa hata fırlatıyoruz
                throw new KeyNotFoundException("İşçi bulunamadı");
           
          if(employee.RegistrationNumber!=employeeUpdateDto.RegistrationNumber&&
                await _context.Employees.AnyAsync(e=>e.RegistrationNumber==employeeUpdateDto.RegistrationNumber&&e.Id!=employeeId))
                throw new InvalidOperationException("Bu sicil numarası zaten kayıtlı");


            // ---- YENİ: Yönetici kontrolleri ----
            if (employeeUpdateDto.ManagerId.HasValue && employeeUpdateDto.ManagerId != employee.ManagerId) // yönetici belirtildiyse kontrol et, null ise "yöneticisi yok" demektir
            {
                // 1) Çalışan kendi kendisinin yöneticisi olamaz
                if (employeeUpdateDto.ManagerId.Value == employee.Id)
                    throw new ArgumentException("Çalışan kendi yöneticisi olamaz");

                // 2) Belirtilen yönetici veritabanında var mı?
                bool managerExists = await _context.Employees.AnyAsync(e => e.Id == employeeUpdateDto.ManagerId.Value);
                if (!managerExists)
                    throw new KeyNotFoundException("Belirtilen yönetici bulunamadı");
            
            // ------------------------------------
            // 3) Döngü kontrolü: yeni yöneticiden yukarı doğru çıkıyoruz.
            // Yolda bu çalışana denk gelirsek, atama döngü oluşturur.
            int? currentId = employeeUpdateDto.ManagerId.Value;
            var visited = new HashSet<int>(); // veritabanında zaten döngü varsa sonsuz döngüye girmemek için

            while (currentId.HasValue && visited.Add(currentId.Value))
            {
                if (currentId.Value == employeeId)
                    throw new ArgumentException ("Bu atama yönetici döngüsü oluşturur");

                int idToFind = currentId.Value;
                currentId = await _context.Employees
                    .Where(e => e.Id == idToFind)
                    .Select(e => e.ManagerId)   // sadece ManagerId kolonunu çekiyoruz
                    .FirstOrDefaultAsync();
            }
        }
            employee.FirstName = employeeUpdateDto.FirstName; // işçinin adını güncelliyoruz
            employee.LastName = employeeUpdateDto.LastName;// işçinin soyadını güncelliyoruz
            employee.RegistrationNumber = employeeUpdateDto.RegistrationNumber; // işçinin sicil numarasını güncelliyoruz
            employee.ManagerId = employeeUpdateDto.ManagerId; // işçinin yöneticisinin Id'sini güncelliyoruz    
                                                              // AsNoTracking() kullanmadığımız için EF Core, employee nesnesini izliyor ve değişiklikleri fark ediyor. Bu yüzden Update metodunu çağırmamıza gerek yok.
                                                              // 
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // İki istek aynı anda geldiyse AnyAsync kontrolünü ikisi de geçebilir;
                // veritabanındaki unique index ikinciyi reddeder → 500 yerine 409 dönsün
                throw new InvalidOperationException("Bu sicil numarası zaten kayıtlı");
            }


            return new EmployeeResponseDto
            {
                Id = employee.Id,
                FirstName = employeeUpdateDto.FirstName, // işçinin adını güncelledikten sonra geri döndürüyoruz
                LastName = employeeUpdateDto.LastName, // işçinin soyadını güncelledikten sonra geri döndürüyoruz
                RegistrationNumber = employeeUpdateDto.RegistrationNumber, // işçinin sicil numarasını güncelledikten sonra geri döndürüyoruz
                ManagerId = employeeUpdateDto.ManagerId // işçinin yöneticisinin Id'sini güncelledikten sonra geri döndürüyoruz 
            };


        }


        public async Task DeleteAsync(int employeeId)
        {
            if (employeeId <= 0) // id 0'dan küçük mü diye kontrol ediyoruz
                throw new  ArgumentOutOfRangeException(nameof(employeeId), "ID geçersiz"); // ID geçersizse hata fırlatıyoruz
            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId); // ID'ye göre işçiyi buluyoruz
            if (employee == null) // işçi bulunamazsa hata fırlatıyoruz
                throw new KeyNotFoundException("İşçi bulunamadı");
            if (await _context.Employees.AnyAsync(e => e.ManagerId == employeeId))
                throw new InvalidOperationException("Bu çalışanın astları var, önce onları başka yöneticiye atayın");

            _context.Employees.Remove(employee); // işçiyi silmek için Remove metodunu kullanıyoruz
            try
            {

                        await _context.SaveChangesAsync(); // değişiklikleri kaydediyoruz
            }

            catch(DbUpdateException)
            {
                throw new InvalidOperationException("Bu çalışanın astları var, önce onları başka yöneticiye atayın");

            }
        }
    }


}
